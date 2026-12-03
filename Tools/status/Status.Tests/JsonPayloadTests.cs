using Tools.Common.Text;
using TUnit.Assertions;
using TUnit.Core;

namespace Status.Tests;

public sealed class JsonPayloadTests
{
    [Test]
    public async Task Extracts_json_after_build_line()
    {
        const string output = "[tool-run] issues: сборка (исходники новее exe)\n{\n  \"counter\": 10\n}\n";

        var json = JsonPayload.Extract(output);

        await Assert.That(json).IsEqualTo("{\n  \"counter\": 10\n}");
    }

    [Test]
    public async Task Extracts_array_payload()
    {
        const string output = "[tool-run] serena-proxy: сборка\n[\n  {\"port\": 9122}\n]\n";

        var json = JsonPayload.Extract(output);

        await Assert.That(json).IsEqualTo("[\n  {\"port\": 9122}\n]");
    }

    [Test]
    public async Task Returns_null_without_json()
    {
        await Assert.That(JsonPayload.Extract("текст без json")).IsNull();
    }
}
