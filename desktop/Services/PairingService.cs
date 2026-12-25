using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StreamFlow.Services;

// Holds the code a phone must send with every request. It is kept outside config.json, which is shared with clients.
public sealed class PairingService
{
    public const string Header = "X-Stream-Flow-Code";
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Length = 10;
    public string Code { get; }
    public PairingService(string? path = null)
    {
        path ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamFlow", "pairing-code.txt");
        string saved = File.Exists(path) ? File.ReadAllText(path).Trim() : "";
        if (saved.Length == Length && saved.All(Alphabet.Contains)) { Code = saved; return; }
        Code = string.Concat(Enumerable.Range(0, Length).Select(_ => Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)]));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, Code);
    }
    public bool Matches(string? candidate) => candidate != null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(candidate), Encoding.UTF8.GetBytes(Code));
}
