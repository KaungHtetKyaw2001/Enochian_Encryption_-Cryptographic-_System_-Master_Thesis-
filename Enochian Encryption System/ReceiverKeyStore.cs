using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Enochian_Encryption_System
{
    /// <summary>
    /// Stores receiver private-key material outside the transmitted package.
    /// Windows DPAPI protects the file for the current Windows user account.
    /// The .enc package never contains this private vector.
    /// </summary>
    internal static class ReceiverKeyStore
    {
        private const int CryptProtectUiForbidden = 0x1;
        private const int KeyStoreVersion = 1;

        private static string StorePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Enochian Encryption System",
            "receiver-key.dpapi");

        private static string PackageEncryptionStorePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Enochian Encryption System",
            "receiver-package-rsa.dpapi");

        public static bool PackageEncryptionKeyExists => File.Exists(PackageEncryptionStorePath);

        /// <summary>True when a receiver key store already exists for this Windows user.</summary>
        // Exists refers to the original Enochian-vector store because Save() uses
        // it to prevent overwriting that identity. AnyIdentityStoreExists also sees
        // the separate RSA transport-key store for recovery/reset handling.
        public static bool Exists => File.Exists(StorePath);
        public static bool AnyIdentityStoreExists => File.Exists(StorePath) || File.Exists(PackageEncryptionStorePath);

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int Length;
            public IntPtr Data;
        }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(
            ref DataBlob dataIn,
            string description,
            IntPtr optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            int flags,
            out DataBlob dataOut);

        [DllImport("crypt32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(
            ref DataBlob dataIn,
            IntPtr description,
            IntPtr optionalEntropy,
            IntPtr reserved,
            IntPtr prompt,
            int flags,
            out DataBlob dataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);


        /// <summary>
        /// Moves the current protected identity to a timestamped backup file.
        /// This is only called after an explicit user confirmation in the receiver UI.
        /// Earlier packages can still be decrypted by restoring the matching backup.
        /// </summary>
        public static string? ArchiveExistingStore()
        {
            if (!File.Exists(StorePath) && !File.Exists(PackageEncryptionStorePath))
                return null;

            string suffix = ".backup_" +
                DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture);
            System.Collections.Generic.List<string> backups = new System.Collections.Generic.List<string>();

            if (File.Exists(StorePath))
            {
                string backupPath = StorePath + suffix;
                File.Move(StorePath, backupPath);
                backups.Add(backupPath);
            }

            if (File.Exists(PackageEncryptionStorePath))
            {
                string backupPath = PackageEncryptionStorePath + suffix;
                File.Move(PackageEncryptionStorePath, backupPath);
                backups.Add(backupPath);
            }

            return backups.Count == 0 ? null : string.Join(Environment.NewLine, backups);
        }

        public static void Save(int[] privateVector, int[] publicVector, int modulus, int multiplier)
        {
            ValidateKey(privateVector, publicVector, modulus, multiplier);

            // Never silently replace an existing receiver identity. The UI must first
            // archive it through the explicit Reset Identity action.
            if (Exists)
                throw new IOException("A receiver identity already exists. Use Reset Identity to archive it before generating another key.");

            byte[] clearBytes;
            using (MemoryStream memory = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(memory, Encoding.UTF8, leaveOpen: true))
                {
                    writer.Write(KeyStoreVersion);
                    writer.Write(privateVector.Length);
                    foreach (int value in privateVector)
                        writer.Write(value);
                    writer.Write(publicVector.Length);
                    foreach (int value in publicVector)
                        writer.Write(value);
                    writer.Write(modulus);
                    writer.Write(multiplier);
                    writer.Flush();
                }
                clearBytes = memory.ToArray();
            }

            byte[] protectedBytes = null;
            try
            {
                protectedBytes = ProtectForCurrentWindowsUser(clearBytes);
                string directory = Path.GetDirectoryName(StorePath);
                Directory.CreateDirectory(directory);
                string temporaryPath = StorePath + ".tmp";
                try
                {
                    File.WriteAllBytes(temporaryPath, protectedBytes);
                    // No overwrite: if another process created a key meanwhile, fail safely.
                    File.Move(temporaryPath, StorePath);
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clearBytes);
                if (protectedBytes != null)
                    CryptographicOperations.ZeroMemory(protectedBytes);
            }
        }


        /// <summary>
        /// Saves the receiver-only RSA package key used to wrap random AES content keys.
        /// The PKCS#8 private key is protected with Windows DPAPI and never exported.
        /// </summary>
        public static void SavePackageEncryptionPrivateKey(byte[] privateKeyPkcs8)
        {
            if (privateKeyPkcs8 == null || privateKeyPkcs8.Length == 0)
                throw new ArgumentException("A package private key is required.", nameof(privateKeyPkcs8));

            using (RSA rsa = RSA.Create())
            {
                rsa.ImportPkcs8PrivateKey(privateKeyPkcs8, out int bytesRead);
                if (bytesRead != privateKeyPkcs8.Length || rsa.KeySize < 2048)
                    throw new CryptographicException("The package private key must be a valid RSA key of at least 2048 bits.");
            }

            if (PackageEncryptionKeyExists)
                throw new IOException("A receiver package private key already exists. Archive the receiver identity before replacing it.");

            byte[] protectedBytes = ProtectForCurrentWindowsUser(privateKeyPkcs8);
            try
            {
                string directory = Path.GetDirectoryName(PackageEncryptionStorePath)!;
                Directory.CreateDirectory(directory);
                string temporaryPath = PackageEncryptionStorePath + ".tmp";
                try
                {
                    File.WriteAllBytes(temporaryPath, protectedBytes);
                    File.Move(temporaryPath, PackageEncryptionStorePath);
                }
                finally
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(protectedBytes);
            }
        }

        /// <summary>Loads the receiver-only RSA private key from the current Windows user's DPAPI store.</summary>
        public static bool TryLoadPackageEncryptionPrivateKey(out byte[] privateKeyPkcs8, out string error)
        {
            privateKeyPkcs8 = Array.Empty<byte>();
            error = string.Empty;
            try
            {
                if (!File.Exists(PackageEncryptionStorePath))
                {
                    error = "No receiver package-encryption private key exists on this computer. Generate or upgrade the receiver identity first.";
                    return false;
                }

                byte[] protectedBytes = File.ReadAllBytes(PackageEncryptionStorePath);
                byte[] clearBytes = Array.Empty<byte>();
                try
                {
                    clearBytes = UnprotectForCurrentWindowsUser(protectedBytes);
                    using (RSA rsa = RSA.Create())
                    {
                        rsa.ImportPkcs8PrivateKey(clearBytes, out int bytesRead);
                        if (bytesRead != clearBytes.Length || rsa.KeySize < 2048)
                            throw new CryptographicException("The stored RSA package private key is invalid.");
                    }

                    privateKeyPkcs8 = clearBytes;
                    clearBytes = Array.Empty<byte>(); // ownership transferred to caller
                    return true;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(protectedBytes);
                    if (clearBytes.Length > 0)
                        CryptographicOperations.ZeroMemory(clearBytes);
                }
            }
            catch (Exception ex)
            {
                error = "The receiver package private key could not be loaded: " + ex.Message;
                return false;
            }
        }

        /// <summary>Archives only the package RSA private-key store; used for safe rollback.</summary>
        public static string? ArchivePackageEncryptionKeyStore()
        {
            if (!File.Exists(PackageEncryptionStorePath))
                return null;

            string backupPath = PackageEncryptionStorePath + ".backup_" +
                DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture);
            File.Move(PackageEncryptionStorePath, backupPath);
            return backupPath;
        }

        public static bool TryLoad(
            out int[] privateVector,
            out int[] publicVector,
            out int modulus,
            out int multiplier,
            out string error)
        {
            privateVector = Array.Empty<int>();
            publicVector = Array.Empty<int>();
            modulus = 0;
            multiplier = 0;
            error = string.Empty;

            try
            {
                if (!File.Exists(StorePath))
                {
                    error = "No protected receiver key is stored for this Windows user. Open the receiver-side Decrypt screen, select Generate Receiver Key, then calculate/save the generated public key first.";
                    return false;
                }

                byte[] protectedBytes = File.ReadAllBytes(StorePath);
                byte[] clearBytes = null;
                try
                {
                    clearBytes = UnprotectForCurrentWindowsUser(protectedBytes);
                    using MemoryStream memory = new MemoryStream(clearBytes, writable: false);
                    using BinaryReader reader = new BinaryReader(memory, Encoding.UTF8, leaveOpen: false);

                    int version = reader.ReadInt32();
                    if (version != KeyStoreVersion)
                        throw new InvalidDataException("The local receiver-key file has an unsupported version.");

                    int privateLength = reader.ReadInt32();
                    if (privateLength != 3)
                        throw new InvalidDataException("The locally stored private vector has an invalid length.");
                    privateVector = new int[privateLength];
                    for (int i = 0; i < privateLength; i++)
                        privateVector[i] = reader.ReadInt32();

                    int publicLength = reader.ReadInt32();
                    if (publicLength != 3)
                        throw new InvalidDataException("The locally stored public vector has an invalid length.");
                    publicVector = new int[publicLength];
                    for (int i = 0; i < publicLength; i++)
                        publicVector[i] = reader.ReadInt32();

                    modulus = reader.ReadInt32();
                    multiplier = reader.ReadInt32();
                    if (memory.Position != memory.Length)
                        throw new InvalidDataException("The local receiver-key file contains unexpected trailing data.");

                    ValidateKey(privateVector, publicVector, modulus, multiplier);
                    return true;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(protectedBytes);
                    if (clearBytes != null)
                        CryptographicOperations.ZeroMemory(clearBytes);
                }
            }
            catch (Exception ex)
            {
                error = "The protected receiver key could not be loaded: " + ex.Message;
                return false;
            }
        }

        public static bool HasUniqueSubsetSums(int[] values)
        {
            if (values == null || values.Length != 3 || values.Any(v => v <= 0))
                return false;

            var sums = new System.Collections.Generic.HashSet<int>();
            for (int mask = 0; mask < (1 << values.Length); mask++)
            {
                int sum = 0;
                for (int bit = 0; bit < values.Length; bit++)
                {
                    if ((mask & (1 << bit)) != 0)
                        sum += values[bit];
                }
                if (!sums.Add(sum))
                    return false;
            }
            return true;
        }

        private static void ValidateKey(int[] privateVector, int[] publicVector, int modulus, int multiplier)
        {
            if (privateVector == null || publicVector == null || privateVector.Length != 3 || publicVector.Length != 3)
                throw new InvalidDataException("The receiver key must contain exactly three private and public values.");
            if (!HasUniqueSubsetSums(privateVector))
                throw new InvalidDataException("The receiver private vector has ambiguous subset sums. Generate a new receiver key.");
            if (modulus <= privateVector.Sum())
                throw new InvalidDataException("The receiver modulus must be greater than the sum of the private vector.");
            if (multiplier <= 0 || GreatestCommonDivisor(modulus, multiplier) != 1)
                throw new InvalidDataException("The receiver multiplier must be invertible modulo the receiver modulus.");

            for (int i = 0; i < 3; i++)
            {
                int expected = (int)(((long)privateVector[i] * multiplier) % modulus);
                if (publicVector[i] != expected)
                    throw new InvalidDataException("The receiver public key does not match its private key and parameters.");
            }
        }

        private static int GreatestCommonDivisor(int a, int b)
        {
            while (b != 0)
            {
                int temporary = b;
                b = a % b;
                a = temporary;
            }
            return Math.Abs(a);
        }

        private static byte[] ProtectForCurrentWindowsUser(byte[] clearBytes)
        {
            DataBlob input = AllocateBlob(clearBytes);
            DataBlob output = default;
            try
            {
                if (!CryptProtectData(
                    ref input,
                    "Enochian receiver private key",
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                return CopyBlob(output);
            }
            finally
            {
                FreeInputBlob(input);
                if (output.Data != IntPtr.Zero)
                    LocalFree(output.Data);
            }
        }

        private static byte[] UnprotectForCurrentWindowsUser(byte[] protectedBytes)
        {
            DataBlob input = AllocateBlob(protectedBytes);
            DataBlob output = default;
            try
            {
                if (!CryptUnprotectData(
                    ref input,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    CryptProtectUiForbidden,
                    out output))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                return CopyBlob(output);
            }
            finally
            {
                FreeInputBlob(input);
                if (output.Data != IntPtr.Zero)
                    LocalFree(output.Data);
            }
        }

        private static DataBlob AllocateBlob(byte[] bytes)
        {
            IntPtr pointer = Marshal.AllocHGlobal(bytes.Length);
            Marshal.Copy(bytes, 0, pointer, bytes.Length);
            return new DataBlob { Length = bytes.Length, Data = pointer };
        }

        private static byte[] CopyBlob(DataBlob blob)
        {
            if (blob.Data == IntPtr.Zero || blob.Length <= 0)
                throw new InvalidDataException("Windows returned an empty protected-data buffer.");

            byte[] bytes = new byte[blob.Length];
            Marshal.Copy(blob.Data, bytes, 0, blob.Length);
            return bytes;
        }

        private static void FreeInputBlob(DataBlob blob)
        {
            if (blob.Data != IntPtr.Zero)
            {
                // The unmanaged copy contains key material; overwrite it before freeing.
                for (int offset = 0; offset < blob.Length; offset++)
                    Marshal.WriteByte(blob.Data, offset, 0);
                Marshal.FreeHGlobal(blob.Data);
            }
        }
    }
}
