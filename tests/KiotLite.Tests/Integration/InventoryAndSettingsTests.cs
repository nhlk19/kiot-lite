using FluentValidation;
using KiotLite.Tests.Infrastructure;
using KiotLite.Web.Domain.Common;
using KiotLite.Web.Domain.Entities;
using KiotLite.Web.Domain.Enums;
using KiotLite.Web.Services;
using KiotLite.Web.Validators;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Minio;

namespace KiotLite.Tests.Integration;

[Collection(nameof(PostgresCollection))]
public sealed class InventoryAndSettingsTests(PostgresTestFixture fixture)
{
    [Fact]
    public async Task SettingsService_UpdatesStoreWalletsAndCatalogs()
    {
        var settings = new SettingsService(fixture.DbFactory);

        var storeSave = await settings.SaveStoreSettingsAsync(new StoreSettingDto(
            "Cửa hàng Hùng Dũng",
            "0901234567",
            "123 QL1A",
            null,
            PrintSizes.A5,
            3,
            "Cảm ơn Quý khách!",
            "970418",
            "123456789",
            "HUNG DUNG"));
        Assert.True(storeSave.Success);
        Assert.Equal("Cửa hàng Hùng Dũng", storeSave.Data!.StoreName);

        var walletCreate = await settings.SaveFundAccountAsync(new SaveFundAccountRequest(
            null,
            "Ví MoMo test",
            FundAccountTypes.EWallet,
            "MoMo",
            "0901234567",
            500000m));
        Assert.True(walletCreate.Success);
        Assert.Equal(500000m, walletCreate.Data!.CurrentBalance);

        // Cleanup custom wallet
        var deleted = await settings.DeleteFundAccountAsync(walletCreate.Data.Id);
        Assert.True(deleted.Success);

        // Cannot delete system wallet CASH
        var wallets = await settings.GetFundAccountsAsync();
        var cash = wallets.First(w => w.Code == "CASH");
        var delCash = await settings.DeleteFundAccountAsync(cash.Id);
        Assert.False(delCash.Success);

        // Restore store_settings default name
        await settings.SaveStoreSettingsAsync(new StoreSettingDto(
            "Kiot", "", "", null, PrintSizes.A5, 2, "Cảm ơn Quý khách đã ủng hộ!", null, null, null));
    }

    [Fact]
    public async Task InventoryAndPricing_CreateSearchResolveAndLockBaseUomAfterTransaction()
    {
        var minio = new MinioClient().WithEndpoint("localhost:9000").WithCredentials("k", "s").Build();
        var cfg = new ConfigurationBuilder().Build();
        var media = new MediaService(minio, cfg);
        IValidator<SaveProductRequest> validator = new SaveProductValidator();
        var inv = new InventoryService(fixture.DbFactory, validator, media);
        var pricing = new PricingService(fixture.DbFactory);
        var settings = new SettingsService(fixture.DbFactory);

        var groups = await settings.GetCatalogItemsAsync("customerGroups");
        var retailId = groups.First(g => g.Code == "RETAIL").Id;
        var garaId = groups.First(g => g.Code == "MECHANIC_GARAGE").Id;

        var catRes = await settings.UpsertCatalogItemAsync(
            "categories",
            new CatalogItemDto(0, "", "Dầu nhớt test", null, null, 0, 0, false, false, true, false));
        Assert.True(catRes.Success);
        var catId = (await settings.GetCatalogItemsAsync("categories")).First(c => c.Name == "Dầu nhớt test").Id;

        var saveRes = await inv.SaveProductAsync(new SaveProductRequest(
            Id: null,
            Sku: null,
            Name: "Dầu nhớt Castrol Power 1",
            CategoryId: catId,
            StorageLocation: "Kệ A1 - Tầng 2",
            BaseUomName: "Chai",
            MinStock: 5m,
            MaxStock: 50m,
            Description: "Test SKU",
            Uoms:
            [
                new ProductUomInput(null, "Chai", 1m, true, "893501120999", true, false,
                    new Dictionary<long, decimal> { [retailId] = 120000m, [garaId] = 95000m }),
                new ProductUomInput(null, "Thùng", 24m, false, null, true, true,
                    new Dictionary<long, decimal> { [retailId] = 2680000m, [garaId] = 2400000m })
            ],
            Tiers:
            [
                new ProductTierInput("Chai", 24m, "Mua từ 24 chai", TierDiscountTypes.FixedPrice, 94000m, null)
            ],
            Images: []));

        Assert.True(saveRes.Success, saveRes.Error?.Message);
        var productId = saveRes.Data;

        var detail = await inv.GetProductDetailAsync(productId);
        Assert.NotNull(detail);
        Assert.StartsWith("SP-", detail!.Sku);
        Assert.Equal(0m, detail.OnHandQty);
        Assert.Equal(0m, detail.AvgCostPrice);
        Assert.False(detail.HasTransactions);

        // Unaccented search by name, location, and exact barcode
        var byLocation = await inv.SearchProductsAsync(new ProductFilterQuery(Search: "ke a1"));
        Assert.Contains(byLocation, p => p.Id == productId);

        var byBarcode = await inv.SearchProductsAsync(new ProductFilterQuery(Search: "893501120999"));
        Assert.Contains(byBarcode, p => p.Id == productId);

        var globalHits = await inv.SearchGlobalAsync("dau nhot");
        Assert.Contains(globalHits.Products, p => p.Id == productId);

        // Punctuation-only query normalizing to '' must NOT return all products
        var punctuationHits = await inv.SearchProductsAsync(new ProductFilterQuery(Search: "!!!"));
        Assert.Empty(punctuationHits);

        // Category in use cannot be hard-deleted
        var delUsedCat = await settings.DeleteCatalogItemAsync("categories", catId);
        Assert.False(delUsedCat.Success);
        Assert.Equal(DomainErrorCodes.Conflict, delUsedCat.Error!.Code);

        // Pricing MIN check against DB for retail customer KH-LE at qty=24 -> 94,000
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var retailCustId = await db.Customers.Where(c => c.Code == "KH-LE").Select(c => c.Id).SingleAsync();
        var baseUomId = detail.Uoms.First(u => u.IsBase).Id!.Value;

        var resolved = await pricing.ResolvePriceAsync(retailCustId, productId, baseUomId, 24m);
        Assert.Equal(94000m, resolved.UnitPrice);
        Assert.Equal(PriceRuleTypes.TieredQty, resolved.PriceRuleType);

        // Simulate inventory transaction -> base UOM rename must be blocked
        db.InventoryLedger.Add(new InventoryLedger
        {
            ProductId = productId,
            ChangeType = InventoryChangeTypes.AdjustIn,
            QtyDelta = 1m,
            BalanceAfter = 1m,
            UnitCost = 0m,
            RefType = "STOCK_TAKE",
            RefId = 1,
            RefCode = "KK-TEST-001"
        });
        await db.SaveChangesAsync();

        var afterTxDetail = await inv.GetProductDetailAsync(productId);
        Assert.True(afterTxDetail!.HasTransactions);

        var blockedRename = await inv.SaveProductAsync(new SaveProductRequest(
            Id: productId,
            Sku: detail.Sku,
            Name: detail.Name,
            CategoryId: catId,
            StorageLocation: detail.StorageLocation,
            BaseUomName: "Lon",
            MinStock: 5m,
            MaxStock: 50m,
            Description: null,
            Uoms: detail.Uoms,
            Tiers: detail.Tiers,
            Images: []));

        Assert.False(blockedRename.Success);
        Assert.Equal(DomainErrorCodes.ImmutableDocument, blockedRename.Error!.Code);

        // Tier referencing nonexistent UOM must fail ValidationError (not silently dropped)
        var badTierRes = await inv.SaveProductAsync(new SaveProductRequest(
            Id: productId,
            Sku: detail.Sku,
            Name: detail.Name,
            CategoryId: catId,
            StorageLocation: detail.StorageLocation,
            BaseUomName: detail.BaseUomName,
            MinStock: 5m,
            MaxStock: 50m,
            Description: null,
            Uoms: detail.Uoms,
            Tiers: [new ProductTierInput("NonExistentUom", 10m, "Bad tier", TierDiscountTypes.FixedPrice, 50000m, null)],
            Images: []));
        Assert.False(badTierRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, badTierRes.Error!.Code);

        // Multiple images marked IsPrimary=true must normalize to strictly 1 primary image (no 23505 crash)
        var multiPrimaryRes = await inv.SaveProductAsync(new SaveProductRequest(
            Id: productId,
            Sku: detail.Sku,
            Name: detail.Name,
            CategoryId: catId,
            StorageLocation: detail.StorageLocation,
            BaseUomName: detail.BaseUomName,
            MinStock: 5m,
            MaxStock: 50m,
            Description: null,
            Uoms: detail.Uoms,
            Tiers: detail.Tiers,
            Images:
            [
                new ProductImageInput(null, $"products/{productId}/img1.webp", $"products/{productId}/img1_thumb.webp", true, 0),
                new ProductImageInput(null, $"products/{productId}/img2.webp", $"products/{productId}/img2_thumb.webp", true, 1)
            ]));
        Assert.True(multiPrimaryRes.Success, multiPrimaryRes.Error?.Message);
        var savedImages = await db.ProductImages.AsNoTracking().Where(im => im.ProductId == productId).ToListAsync();
        Assert.Equal(2, savedImages.Count);
        Assert.Equal(1, savedImages.Count(im => im.IsPrimary));
    }

    [Fact]
    public async Task BulkCreateProducts_ValidatesAndCreatesMultipleProductsAtomically()
    {
        var minio = new MinioClient().WithEndpoint("localhost:9000").WithCredentials("k", "s").Build();
        var cfg = new ConfigurationBuilder().Build();
        var media = new MediaService(minio, cfg);
        var inv = new InventoryService(fixture.DbFactory, new SaveProductValidator(), media);

        // 1. Empty list fails ValidationError
        var emptyRes = await inv.BulkCreateProductsAsync([]);
        Assert.False(emptyRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, emptyRes.Error!.Code);

        // 2. RetailPrice <= 0 fails ValidationError atomically (neither item is inserted)
        var zeroPriceRes = await inv.BulkCreateProductsAsync(
        [
            new BulkCreateProductItemInput("BULK-ZERO-01", "Hàng giá hợp lệ", null, null, "Cái", 50000m, null, null, null, 2m),
            new BulkCreateProductItemInput("BULK-ZERO-02", "Hàng giá 0đ", null, null, "Cái", 0m, null, null, null, 2m)
        ]);
        Assert.False(zeroPriceRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, zeroPriceRes.Error!.Code);

        var negPriceRes = await inv.BulkCreateProductsAsync(
        [
            new BulkCreateProductItemInput("BULK-NEG-01", "Hàng giá âm", null, null, "Cái", -1000m, null, null, null, 2m)
        ]);
        Assert.False(negPriceRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, negPriceRes.Error!.Code);

        await using (var verifyZeroDb = await fixture.DbFactory.CreateDbContextAsync())
        {
            Assert.False(await verifyZeroDb.Products.AnyAsync(p => p.Sku == "BULK-ZERO-01" || p.Sku == "BULK-ZERO-02" || p.Sku == "BULK-NEG-01"));
        }

        // 3. Duplicate SKU inside batch fails atomically (neither item is inserted)
        var dupBatchRes = await inv.BulkCreateProductsAsync(
        [
            new BulkCreateProductItemInput("BULK-DUP-01", "Hàng thử 1", null, null, "Cái", 50000m, null, null, null, 2m),
            new BulkCreateProductItemInput("bulk-dup-01", "Hàng thử 2", null, null, "Cái", 60000m, null, null, null, 2m)
        ]);
        Assert.False(dupBatchRes.Success);
        Assert.Equal(DomainErrorCodes.ValidationError, dupBatchRes.Error!.Code);

        await using (var verifyDb = await fixture.DbFactory.CreateDbContextAsync())
        {
            Assert.False(await verifyDb.Products.AnyAsync(p => p.Sku == "BULK-DUP-01"));
        }

        // 4. Valid multi-row insert: auto SKU + explicit SKU, OnHandQty = 0, omitted group prices default to RetailPrice
        var okRes = await inv.BulkCreateProductsAsync(
        [
            new BulkCreateProductItemInput(null, "Bugi NGK IRIDIUM", null, "Kệ B2", "Cái", 180000m, 160000m, null, null, 5m),
            new BulkCreateProductItemInput("BULK-OK-02", "Lọc gió Honda Wave", null, "Kệ B3", "Cái", 45000m, null, 38000m, 35000m, 10m)
        ]);
        Assert.True(okRes.Success, okRes.Error?.Message);
        Assert.Equal(2, okRes.Data!.CreatedCount);
        Assert.Equal(2, okRes.Data.CreatedIds.Count);

        var p1 = await inv.GetProductDetailAsync(okRes.Data.CreatedIds[0]);
        var p2 = await inv.GetProductDetailAsync(okRes.Data.CreatedIds[1]);
        Assert.NotNull(p1);
        Assert.NotNull(p2);
        Assert.StartsWith("SP-", p1!.Sku);
        Assert.Equal("BULK-OK-02", p2!.Sku);
        Assert.Equal(0m, p1.OnHandQty);
        Assert.Equal(0m, p2.OnHandQty);

        // Verify group prices on p1: omitted Dealer/Wholesale prices fall back to RetailPrice (180,000), Mechanic = 160,000
        await using var db = await fixture.DbFactory.CreateDbContextAsync();
        var groups = await db.CustomerGroups.AsNoTracking().ToDictionaryAsync(g => g.Code, g => g.Id);
        var p1Prices = await db.ProductGroupPrices.AsNoTracking()
            .Where(gp => gp.ProductId == p1.Id)
            .ToDictionaryAsync(gp => gp.CustomerGroupId, gp => gp.Price);

        Assert.Equal(180000m, p1Prices[groups["RETAIL"]]);
        Assert.Equal(160000m, p1Prices[groups["MECHANIC_GARAGE"]]);
        Assert.Equal(180000m, p1Prices[groups["DEALER_L1"]]);
        Assert.Equal(180000m, p1Prices[groups["WHOLESALE_BULK"]]);
    }
}
