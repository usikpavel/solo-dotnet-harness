using System.Text;

namespace PsUtf8Bom.Features.Conversion;

/// <summary>Однобайтовые кодировки Windows: провайдер кодовых страниц регистрируется один раз на процесс.</summary>
internal static class LegacyEncodings
{
    public static Encoding Cp1251 { get; } = CreateCp1251();

    static Encoding CreateCp1251()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1251);
    }
}
