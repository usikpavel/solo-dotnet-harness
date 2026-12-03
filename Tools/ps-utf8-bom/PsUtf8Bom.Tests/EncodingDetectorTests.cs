using System.Text;
using PsUtf8Bom.Features.Conversion;
using TUnit.Assertions;
using TUnit.Core;

namespace PsUtf8Bom.Tests;

[NotInParallel]
public sealed class EncodingDetectorTests
{
    const string Text = "Write-Host 'Привет'";

    [Test]
    public async Task Utf8_Without_Bom_Is_Utf8()
        => await Assert.That(EncodingDetector.Detect(Encoding.UTF8.GetBytes(Text))).IsEqualTo(EncodingKind.Utf8);

    [Test]
    public async Task Utf8_With_Bom()
        => await Assert.That(EncodingDetector.Detect(WithPreamble(new UTF8Encoding(true), Text))).IsEqualTo(EncodingKind.Utf8Bom);

    [Test]
    public async Task Utf16_Le()
        => await Assert.That(EncodingDetector.Detect(WithPreamble(new UnicodeEncoding(false, true), Text))).IsEqualTo(EncodingKind.Utf16Le);

    [Test]
    public async Task Utf16_Be()
        => await Assert.That(EncodingDetector.Detect(WithPreamble(new UnicodeEncoding(true, true), Text))).IsEqualTo(EncodingKind.Utf16Be);

    [Test]
    public async Task Utf32_Le()
        => await Assert.That(EncodingDetector.Detect(WithPreamble(new UTF32Encoding(false, true), Text))).IsEqualTo(EncodingKind.Utf32Le);

    [Test]
    public async Task Utf32_Be()
        => await Assert.That(EncodingDetector.Detect(WithPreamble(new UTF32Encoding(true, true), Text))).IsEqualTo(EncodingKind.Utf32Be);

    [Test]
    public async Task Cp1251_When_Bytes_Are_Not_Utf8()
        => await Assert.That(EncodingDetector.Detect([0x23, 0x20, 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2])).IsEqualTo(EncodingKind.Cp1251);

    [Test]
    public async Task Binary_When_Zero_Byte_Without_Bom()
        => await Assert.That(EncodingDetector.Detect([0x50, 0x4B, 0x03, 0x04, 0x00, 0x00])).IsEqualTo(EncodingKind.Binary);

    static byte[] WithPreamble(Encoding encoding, string text)
        => [.. encoding.GetPreamble(), .. encoding.GetBytes(text)];
}
