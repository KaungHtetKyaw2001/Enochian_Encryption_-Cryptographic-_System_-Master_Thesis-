using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Enochian_Encryption_System
{
    /// <summary>File-transfer representation of the receiver's PUBLIC keys only.</summary>
    public sealed class ReceiverPublicKeyDocument
    {
        public string MagicNumber { get; set; } = "ENOCHIAN_RECEIVER_PUBLIC_KEY";
        public int Version { get; set; } = 2;
        public int[] PublicVector { get; set; } = Array.Empty<int>();
        public int Modulus { get; set; }
        public int Multiplier { get; set; }
        public string Fingerprint { get; set; } = string.Empty;
        public string PackageEncryptionPublicKey { get; set; } = string.Empty;
        public string PackageKeyFingerprint { get; set; } = string.Empty;
    }

    internal static class ReceiverPublicKeyFile
    {
        private const string MagicNumber = "ENOCHIAN_RECEIVER_PUBLIC_KEY";
        private const int Version = 2;
        private const int MaximumFileSize = 32 * 1024;
        private const int MinimumRsaKeySize = 2048;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = false
        };

        public static string CreateFingerprint(int[] publicVector, int modulus, int multiplier)
        {
            ValidatePublicKey(publicVector, modulus, multiplier);
            string canonical = string.Join("|", new[]
            {
                MagicNumber,
                Version.ToString(CultureInfo.InvariantCulture),
                string.Join(",", publicVector.Select(v => v.ToString(CultureInfo.InvariantCulture))),
                modulus.ToString(CultureInfo.InvariantCulture),
                multiplier.ToString(CultureInfo.InvariantCulture)
            });
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        }

        public static string CreatePackageKeyFingerprint(byte[] rsaSubjectPublicKeyInfo)
        {
            ValidatePackagePublicKey(rsaSubjectPublicKeyInfo);
            using RSA rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(rsaSubjectPublicKeyInfo, out int bytesRead);
            byte[] canonical = rsa.ExportSubjectPublicKeyInfo();
            return Convert.ToHexString(SHA256.HashData(canonical));
        }

        public static void Save(
            string path,
            int[] publicVector,
            int modulus,
            int multiplier,
            byte[] packageEncryptionPublicKeySpki)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A destination path is required.", nameof(path));

            ValidatePublicKey(publicVector, modulus, multiplier);
            ValidatePackagePublicKey(packageEncryptionPublicKeySpki);

            ReceiverPublicKeyDocument document = new ReceiverPublicKeyDocument
            {
                MagicNumber = MagicNumber,
                Version = Version,
                PublicVector = (int[])publicVector.Clone(),
                Modulus = modulus,
                Multiplier = multiplier,
                Fingerprint = CreateFingerprint(publicVector, modulus, multiplier),
                PackageEncryptionPublicKey = Convert.ToBase64String(packageEncryptionPublicKeySpki),
                PackageKeyFingerprint = CreatePackageKeyFingerprint(packageEncryptionPublicKeySpki)
            };

            string json = JsonSerializer.Serialize(document, JsonOptions);
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath)!;
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            string temporaryPath = fullPath + ".tmp";
            File.WriteAllText(temporaryPath, json, new UTF8Encoding(false));
            File.Move(temporaryPath, fullPath, overwrite: true);
        }

        public static ReceiverPublicKeyDocument Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A source path is required.", nameof(path));

            FileInfo info = new FileInfo(path);
            if (!info.Exists)
                throw new FileNotFoundException("The receiver public-key file was not found.", path);
            if (info.Length <= 0 || info.Length > MaximumFileSize)
                throw new InvalidDataException("The receiver public-key file is empty or exceeds the allowed size.");

            string json = File.ReadAllText(path, Encoding.UTF8);
            ReceiverPublicKeyDocument document = JsonSerializer.Deserialize<ReceiverPublicKeyDocument>(json, JsonOptions)
                ?? throw new InvalidDataException("The receiver public-key file is invalid.");

            if (!string.Equals(document.MagicNumber, MagicNumber, StringComparison.Ordinal) || document.Version != Version)
                throw new InvalidDataException("This public-key file is an older version or is not a supported Enochian receiver key. Re-export the public key from the updated receiver application.");

            ValidatePublicKey(document.PublicVector, document.Modulus, document.Multiplier);
            string expectedFingerprint = CreateFingerprint(document.PublicVector, document.Modulus, document.Multiplier);
            if (!FixedTimeHexEquals(expectedFingerprint, document.Fingerprint))
                throw new InvalidDataException("The Enochian public-key fingerprint does not match its public parameters. The file may be damaged or modified.");

            byte[] packagePublicKey;
            try
            {
                packagePublicKey = Convert.FromBase64String(document.PackageEncryptionPublicKey ?? string.Empty);
            }
            catch (FormatException)
            {
                throw new InvalidDataException("The package-encryption public key is malformed.");
            }

            ValidatePackagePublicKey(packagePublicKey);
            string expectedPackageFingerprint = CreatePackageKeyFingerprint(packagePublicKey);
            if (!FixedTimeHexEquals(expectedPackageFingerprint, document.PackageKeyFingerprint))
                throw new InvalidDataException("The package-encryption public-key fingerprint does not match its public key.");

            return document;
        }

        public static void ValidatePublicKey(int[] publicVector, int modulus, int multiplier)
        {
            if (publicVector == null || publicVector.Length != 3)
                throw new InvalidDataException("The receiver public vector must contain exactly three values.");
            if (modulus <= 1)
                throw new InvalidDataException("The receiver modulus must be greater than one.");
            if (multiplier <= 0 || multiplier >= modulus || GreatestCommonDivisor(modulus, multiplier) != 1)
                throw new InvalidDataException("The receiver multiplier must be positive, smaller than the modulus, and coprime with it.");
            if (publicVector.Any(value => value <= 0 || value >= modulus))
                throw new InvalidDataException("Each public-vector value must be positive and smaller than the modulus.");
        }

        private static void ValidatePackagePublicKey(byte[] spki)
        {
            if (spki == null || spki.Length == 0 || spki.Length > 16 * 1024)
                throw new InvalidDataException("The receiver package-encryption public key is missing or invalid.");

            using RSA rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(spki, out int bytesRead);
            if (bytesRead != spki.Length || rsa.KeySize < MinimumRsaKeySize)
                throw new InvalidDataException("The receiver package-encryption RSA public key must be at least 2048 bits.");
        }

        private static bool FixedTimeHexEquals(string expectedHex, string actualHex)
        {
            try
            {
                byte[] expected = Convert.FromHexString(expectedHex ?? string.Empty);
                byte[] actual = Convert.FromHexString(actualHex ?? string.Empty);
                return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static int GreatestCommonDivisor(int a, int b)
        {
            while (b != 0)
            {
                int t = b;
                b = a % b;
                a = t;
            }
            return Math.Abs(a);
        }
    }
}
