using H1R0.Network;
using System;
using System.IO;
using System.Security.Cryptography;

var root = Directory.CreateTempSubdirectory("h1r0-vault-");
try
{
    var keys = Path.Combine(root.FullName, "keys");
    var vault = new PreferenceVault(root.FullName, keys);
    var file = Path.Combine(root.FullName, "appearance.h1vault");
    void Expect(bool previous, byte[] expected)
    {
        if (!vault.Restore(previous).AsSpan().SequenceEqual(expected))
            throw new Exception("Unexpected preferences");
    }
    void Denied(Action operation)
    {
        try { operation(); }
        catch (Exception e) when (e is IOException or CryptographicException or InvalidDataException)
        { return; }
        throw new Exception("Invalid operation accepted");
    }
    Denied(() => vault.Restore(false));
    Denied(() => vault.Backup([0,3,0]));
    vault.Backup([2,0,1]);
    vault.Backup([3,1,2]);
    vault.Backup([1,2,3]);
    Expect(true, [3,1,2]);
    Expect(false, [1,2,3]);
    using (File.Open(file + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Denied(() => vault.Backup([1,1,1]));
    char[] phrase = Convert.ToHexString(RandomNumberGenerator.GetBytes(18)).ToCharArray();
    string recovery = Path.Combine(root.FullName, "copy.h1key");
    vault.ExportKey(recovery, phrase);
    Denied(() => vault.ExportKey(recovery, phrase));
    Denied(() => PreferenceVault.Recover(file + ".previous", recovery, phrase));
    byte[] blob = File.ReadAllBytes(file);
    string key = Path.Combine(keys, Convert.ToHexString(SHA256.HashData(blob)) + ".dpapi");
    byte[] wrapped = File.ReadAllBytes(key);
    File.WriteAllBytes(key, new byte[wrapped.Length]);
    Denied(() => vault.Restore(false));
    if (!PreferenceVault.Recover(file, recovery, phrase).AsSpan().SequenceEqual(new byte[] {1,2,3}))
        throw new Exception("Recovery failed without local key");
    Array.Clear(phrase);
    File.WriteAllBytes(key, wrapped);
    blob[^1] ^= 1;
    File.WriteAllBytes(file, blob);
    Denied(() => vault.Restore(false));
    Denied(() => vault.Backup([1,1,1]));
    Expect(true, [3,1,2]);
    Console.WriteLine("PASS DPAPI recovery, validation, rotation, locking and tamper rejection");
}
finally { root.Delete(true); }
