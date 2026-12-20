using System.Text.Json;
using KiotLite.Web.Services;

namespace KiotLite.Tests.Unit;

public sealed class AlertServiceTests
{
    private static StoreAlertsDto CreateSampleAlerts() =>
        new(
            StockAlerts:
            [
                new StockAlertItemDto(1, "SP-0001", "Dầu nhớt A", "Kệ A1", "Chai", 2m, 0m, 2m, 5m, 50m, "LOW"),
                new StockAlertItemDto(2, "SP-0002", "Bugi B", "Kệ B1", "Cái", 0m, 0m, 0m, 5m, 50m, "ZERO")
            ],
            OverdueArAlerts:
            [
                new OverdueArAlertItemDto(10, "Gara A", "0901", "Thợ", 500_000m, 10_000_000m, 500_000m, 3)
            ],
            DueApAlerts:
            [
                new DueApAlertItemDto(20, "PN-001", 3, "NCC A", new DateOnly(2026, 12, 17), 1_000_000m, false, 0, "Đến hạn hôm nay")
            ]);

    [Fact]
    public void PruneSeenKeys_RemovesExpiredKeysAndKeepsActiveKeys()
    {
        var alerts = CreateSampleAlerts();
        var activeStockKey = AlertService.GetKey(alerts.StockAlerts[0]);
        var activeArKey = AlertService.GetKey(alerts.OverdueArAlerts[0]);

        var seen = new HashSet<string>(StringComparer.Ordinal)
        {
            activeStockKey,
            activeArKey,
            "S:999:LOW:1:1",
            "AR:888:5:100000",
            "AP:777:1:200000"
        };

        AlertService.PruneSeenKeys(alerts, seen);

        Assert.Equal(2, seen.Count);
        Assert.Contains(activeStockKey, seen);
        Assert.Contains(activeArKey, seen);
    }

    [Fact]
    public void SerializeSeenKeys_PrunesStaleKeysBeforeApplyingCap()
    {
        var alerts = CreateSampleAlerts();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < 250; i++)
            seen.Add($"S:9{i:D4}:LOW:1:1");

        AlertService.AddAllKeys(alerts, seen);
        Assert.Equal(0, AlertService.CountUnread(alerts, seen));

        var json = AlertService.SerializeSeenKeys(alerts, seen, maxCount: 200);
        var parsed = AlertService.DeserializeSeenKeys(json);

        Assert.Equal(alerts.TotalCount, parsed.Count);
        Assert.Equal(0, AlertService.CountUnread(alerts, parsed));
    }

    [Fact]
    public void DeserializeSeenKeys_HandlesNullEmptyAndInvalidJson()
    {
        Assert.Empty(AlertService.DeserializeSeenKeys(null));
        Assert.Empty(AlertService.DeserializeSeenKeys("   "));
        Assert.Empty(AlertService.DeserializeSeenKeys("[]"));
        Assert.Empty(AlertService.DeserializeSeenKeys("{not-valid-json"));

        var valid = JsonSerializer.Serialize(new string?[] { "S:1:LOW:2:2", null, "", "   ", "AP:20:0:1000000" });
        var loaded = AlertService.DeserializeSeenKeys(valid);
        Assert.Equal(2, loaded.Count);
        Assert.Contains("S:1:LOW:2:2", loaded);
        Assert.Contains("AP:20:0:1000000", loaded);
    }
}
