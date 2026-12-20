using System.Text;
using QRCoder;

namespace KiotLite.Web.Domain.Common;

/// <summary>
/// Builds standard NAPAS VietQR EMVCo payloads and renders SVG/PNG QR codes via QRCoder.
/// </summary>
public static class VietQrHelper
{
    public static string BuildEmvCoPayload(
        string bankBin,
        string accountNo,
        decimal? amount = null,
        string? addInfo = null)
    {
        var cleanBin = bankBin.Trim();
        var cleanAcc = accountNo.Trim();
        var roundedAmt = amount.HasValue && amount.Value > 0m ? MoneyMath.RoundVnd(amount.Value) : 0m;

        var consumerAccount = Tlv("00", cleanBin) + Tlv("01", cleanAcc);
        var merchantAccountInfo = Tlv("00", "A000000727")
                                  + Tlv("01", consumerAccount)
                                  + Tlv("02", "QRIBFTTA");

        var sb = new StringBuilder();
        sb.Append(Tlv("00", "01"));
        sb.Append(Tlv("01", roundedAmt > 0m ? "12" : "11"));
        sb.Append(Tlv("38", merchantAccountInfo));
        sb.Append(Tlv("53", "704"));
        if (roundedAmt > 0m)
        {
            sb.Append(Tlv("54", ((long)roundedAmt).ToString()));
        }
        sb.Append(Tlv("58", "VN"));

        if (!string.IsNullOrWhiteSpace(addInfo))
        {
            var sanitized = SanitizeAsciiPurpose(addInfo);
            if (!string.IsNullOrEmpty(sanitized))
            {
                sb.Append(Tlv("62", Tlv("08", sanitized)));
            }
        }

        sb.Append("6304");
        var crc = ComputeCrc16Ccitt(sb.ToString());
        sb.Append(crc);
        return sb.ToString();
    }

    public static string GenerateSvg(string payload, int pixelsPerModule = 3)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var svg = new SvgQRCode(data);
        return svg.GetGraphic(
            pixelsPerModule,
            "#0f172a",
            "#ffffff",
            drawQuietZones: false,
            sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    public static byte[] GeneratePng(string payload, int pixelsPerModule = 6)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(pixelsPerModule);
    }

    private static string Tlv(string id, string value)
    {
        var len = value.Length;
        return $"{id}{len:D2}{value}";
    }

    private static string SanitizeAsciiPurpose(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            if ((ch >= 'A' && ch <= 'Z')
                || (ch >= 'a' && ch <= 'z')
                || (ch >= '0' && ch <= '9')
                || ch == '-'
                || ch == ' ')
            {
                sb.Append(ch);
            }

            if (sb.Length >= 25)
                break;
        }

        return sb.ToString().Trim();
    }

    private static string ComputeCrc16Ccitt(string input)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.ASCII.GetBytes(input))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0
                    ? (ushort)((crc << 1) ^ 0x1021)
                    : (ushort)(crc << 1);
            }
        }

        return crc.ToString("X4");
    }
}
