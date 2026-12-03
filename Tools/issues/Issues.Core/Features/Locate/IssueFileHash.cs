using System.Security.Cryptography;

namespace Issues.Core.Features.Locate;

/// <summary>
/// SHA-256 содержимого файла задачи — одна величина для индекса, просмотрщика и переноса:
/// агент подтверждает ровно ту версию, которую видел.
/// </summary>
public static class IssueFileHash
{
    public static string OfFile(string path) => OfBytes(File.ReadAllBytes(path));

    public static string OfBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
