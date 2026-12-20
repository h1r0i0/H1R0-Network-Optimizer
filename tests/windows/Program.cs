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
    byte[] oldest = File.ReadAllBytes(file);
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
    var history = new VaultHistory(keys, file);
    var state = history.Load() ?? throw new Exception("Missing generation");
    if (state.Generation != 3) throw new Exception("Unexpected generation");
    string prior = file + ".previous";
    byte[] previousBlob = File.ReadAllBytes(prior);
    File.WriteAllBytes(file, oldest);
    Denied(() => vault.Restore(false));
    Denied(() => vault.Backup([0,0,0]));
    Denied(() => vault.ExportKey(recovery + ".retry", phrase));
    Expect(true, [3,1,2]);
    File.WriteAllBytes(file, blob);
    File.WriteAllBytes(prior, oldest);
    Denied(() => vault.Restore(true));
    File.WriteAllBytes(prior, previousBlob);
    using (history.Lock()) Denied(() => vault.Restore(false));

    // Interrupted after intent, before replacement. Old committed version remains current.
    history.Save(state with { Pending = RandomNumberGenerator.GetBytes(32) });
    Expect(false, [1,2,3]);
    if (history.Load()!.Generation != 3) throw new Exception("Phantom commit");
    // Interrupted after replacement. Only the precise candidate may finish the intent.
    history.Save(new VaultHistory.State(2, SHA256.HashData(previousBlob),
        SHA256.HashData(oldest), SHA256.HashData(blob)));
    File.WriteAllBytes(file, oldest);
    Denied(() => vault.Restore(false));
    File.WriteAllBytes(file, blob);
    Expect(false, [1,2,3]);
    Expect(true, [3,1,2]);
    if (history.Load()!.Generation != 3) throw new Exception("Missing commit");

    var marker = Directory.GetFiles(keys, "*.history.dpapi")[0];
    var savedMarker = File.ReadAllBytes(marker);
    File.WriteAllBytes(marker, new byte[32]);
    Denied(() => vault.Restore(false));
    Denied(() => vault.Backup([1,1,1]));
    File.Delete(marker);
    Denied(() => vault.Restore(false));
    File.WriteAllBytes(marker, savedMarker);
    Expect(false, [1,2,3]);

    // Legacy enrolment authenticates the old DPAPI key before pinning its digest.
    var legacy = Directory.CreateDirectory(Path.Combine(root.FullName,"legacy")).FullName;
    var legacyFile = Path.Combine(legacy, "appearance.h1vault");
    var original = RandomNumberGenerator.GetBytes(32);
    var context = "H1R0/desktop/preferences/v1"u8.ToArray();
    var v1 = VaultEnvelope.Seal(original, [0,2,1], context);
    File.WriteAllBytes(legacyFile, v1);
    File.WriteAllBytes(Path.Combine(keys, Convert.ToHexString(SHA256.HashData(v1))+".dpapi"),
        ProtectedData.Protect(original, context, DataProtectionScope.CurrentUser));
    CryptographicOperations.ZeroMemory(original);
    var migrated = new PreferenceVault(legacy, keys);
    migrated.Backup([2,1,0]);
    if (!migrated.Restore(true).AsSpan().SequenceEqual(new byte[] {0,2,1}))
        throw new Exception("Migration failed");
    File.WriteAllBytes(legacyFile, v1);
    Denied(() => migrated.Restore(false));
    var portable = Directory.CreateDirectory(Path.Combine(root.FullName, "portable")).FullName;
    string moved = portable + "-moved";
    var portableVault = new PreferenceVault(portable, keys);
    portableVault.Backup([1,0,0]);
    portableVault.Backup([2,1,2]);
    Directory.Move(portable, moved);
    var movedVault = new PreferenceVault(moved, keys);
    if (!movedVault.Restore(false).AsSpan().SequenceEqual(new byte[] {2,1,2}))
        throw new Exception("Portable move lost current version");
    movedVault.Backup([0,1,3]);
    if (!movedVault.Restore(true).AsSpan().SequenceEqual(new byte[] {2,1,2}))
        throw new Exception("Rotation after move lost previous version");
    var copy = Directory.CreateDirectory(portable + "-stale").FullName;
    File.Copy(Path.Combine(moved,"appearance.h1vault.previous"), Path.Combine(copy,"appearance.h1vault"));
    Denied(() => new PreferenceVault(copy,keys).Restore(false));
    Console.WriteLine("PASS portable relocation and rejection of stale clone");
    Console.WriteLine("PASS generation, replay rejection, crash reconciliation and migration");
    string key = Path.Combine(keys, Convert.ToHexString(SHA256.HashData(blob)) + ".dpapi");
    byte[] wrapped = File.ReadAllBytes(key);
    File.Delete(key);
    Denied(() => vault.Restore(false));
    Denied(() => vault.Backup([1,1,1]));
    Denied(() => vault.ExportKey(recovery+".missing",phrase));
    Expect(true, [3,1,2]);
    if (!PreferenceVault.Recover(file,recovery,phrase).AsSpan().SequenceEqual(new byte[]{1,2,3}))
        throw new Exception("Exported recovery failed after key deletion");
    Console.WriteLine("PASS missing DPAPI key denies rotation and export, separate recovery still works");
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
