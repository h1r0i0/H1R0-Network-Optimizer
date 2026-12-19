using System;
using System.Security.Cryptography;
using H1R0.Network;

byte[] key = Convert.FromBase64String(Console.ReadLine()!);
byte[] blob = Convert.FromBase64String(Console.ReadLine()!);
var context = "synthetic/test"u8;
byte[] decoded = VaultEnvelope.Open(key, blob, context);
for (int i = 0; i < blob.Length; ++i)
{
    blob[i] ^= 1;
    try
    {
        VaultEnvelope.Open(key, blob, context);
        throw new Exception("Corruption accepted");
    }
    catch (CryptographicException) { }
    blob[i] ^= 1;
}
try
{
    VaultEnvelope.Open(key, blob, "other"u8);
    throw new Exception("Context mismatch accepted");
}
catch (CryptographicException) { }
Console.WriteLine(Convert.ToBase64String(VaultEnvelope.Seal(key, decoded, context)));
