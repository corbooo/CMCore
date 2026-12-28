using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace CMCore.Mobile.Services;

public static class SshIdentityService
{
    private const string KeyName = "cm_core_ssh_private_key";

    private const string PiConsoleKey = "cm_core_pi_console_private_key";

    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<bool> HasIdentityAsync() { return !string.IsNullOrWhiteSpace(await SecureStorage.Default.GetAsync(KeyName)); }

    internal static async Task<string> GetPrivateKeyAsync(bool piConsole = false)
    {
        string? pem = await SecureStorage.Default.GetAsync(piConsole ? PiConsoleKey : KeyName);

        if (string.IsNullOrWhiteSpace(pem)) throw new InvalidOperationException(piConsole ? "Copy and authorize the Pi console key in Connection settings." : "Set up your SSH key first.");

        return pem;
    }

    public static Task<string> GetPublicKeyAsync() => PublicKeyAsync(KeyName, "cm-core-mobile");
    internal static Task<string> GetPiConsolePublicKeyAsync() => PublicKeyAsync(PiConsoleKey, "cm-pi-console");

    private static async Task<string> PublicKeyAsync(string keyName, string comment)
    {
        await Gate.WaitAsync();

        try
        {
            string? pem = await SecureStorage.Default.GetAsync(keyName);

            using var rsa = RSA.Create();

            if (string.IsNullOrWhiteSpace(pem))
            {
                rsa.KeySize = 3072;

                pem = rsa.ExportRSAPrivateKeyPem();

                await SecureStorage.Default.SetAsync(keyName, pem);
            }
            else { rsa.ImportFromPem(pem); }

            var parameters = rsa.ExportParameters(false);

            using var stream = new MemoryStream();

            WriteField(stream, Encoding.ASCII.GetBytes("ssh-rsa"));
            WriteInteger(stream, parameters.Exponent!);
            WriteInteger(stream, parameters.Modulus!);

            return $"ssh-rsa {Convert.ToBase64String(stream.ToArray())} {comment}";
        }
        finally { Gate.Release(); }
    }

    private static void WriteField(Stream stream, byte[] value)
    {
        Span<byte> length = stackalloc byte[4];

        BinaryPrimitives.WriteInt32BigEndian(length, value.Length);

        stream.Write(length);
        stream.Write(value);
    }

    private static void WriteInteger(Stream stream, byte[] value)
    {
        if ((value[0] & 0x80) != 0) value = new byte[] { 0 }.Concat(value).ToArray();

        WriteField(stream, value);
    }
}