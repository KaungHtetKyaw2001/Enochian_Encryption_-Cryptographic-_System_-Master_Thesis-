using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Enochian_Encryption_System
{
    /// <summary>
    /// Recipient-bound hybrid package envelope. The sender wraps a random AES-256
    /// content key with the receiver's RSA public key (OAEP-SHA-256); AES-GCM
    /// encrypts and authenticates the payload. No shared password is used.
    /// </summary>
    [Serializable]
    public sealed class EncryptedPackageEnvelope
    {
        public string MagicNumber { get; set; } = PackageCrypto.EnvelopeMagicNumber;
        public string RecipientPackageKeyFingerprint { get; set; } = string.Empty;
        public byte[] WrappedContentKey { get; set; } = Array.Empty<byte>();
        public byte[] Nonce { get; set; } = Array.Empty<byte>();
        public byte[] Ciphertext { get; set; } = Array.Empty<byte>();
        public byte[] AuthenticationTag { get; set; } = Array.Empty<byte>();

        public EncryptedPackageEnvelope() { }
    }

    internal static class PackageCrypto
    {
        internal const string EnvelopeMagicNumber = "ENOCHIAN_HYBRID_AEAD_V2";
        private const string PayloadMagic = "ENOCHIAN_SECURE_V1";
        private const int AesKeySize = 32;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private const int MinimumRsaKeySize = 2048;

        public static string CreatePackageKeyFingerprint(byte[] subjectPublicKeyInfo)
        {
            if (subjectPublicKeyInfo == null || subjectPublicKeyInfo.Length == 0)
                throw new ArgumentException("The receiver package public key is missing.", nameof(subjectPublicKeyInfo));

            using RSA rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(subjectPublicKeyInfo, out int bytesRead);
            if (bytesRead != subjectPublicKeyInfo.Length || rsa.KeySize < MinimumRsaKeySize)
                throw new CryptographicException("The receiver package public key is invalid or smaller than 2048 bits.");

            byte[] canonicalPublicKey = rsa.ExportSubjectPublicKeyInfo();
            byte[] hash = SHA256.HashData(canonicalPublicKey);
            return Convert.ToHexString(hash);
        }

        public static EncryptedPackageEnvelope EncryptPayload(
            EnochianPayload payload,
            byte[] recipientPublicKeySpki,
            string expectedRecipientKeyFingerprint)
        {
            if (payload == null)
                throw new ArgumentNullException(nameof(payload));
            if (!string.Equals(payload.MagicNumber, PayloadMagic, StringComparison.Ordinal))
                throw new InvalidDataException("The payload version is not supported.");

            string actualFingerprint = CreatePackageKeyFingerprint(recipientPublicKeySpki);
            if (string.IsNullOrWhiteSpace(expectedRecipientKeyFingerprint) ||
                !FixedTimeHexEquals(actualFingerprint, expectedRecipientKeyFingerprint))
            {
                throw new CryptographicException("The imported receiver package public key does not match its fingerprint.");
            }

            // Never serialize receiver private material, even if a caller populated it.
            payload.ReceiverPrivateVector = null;

            byte[] plaintext;
            XmlSerializer payloadSerializer = new XmlSerializer(typeof(EnochianPayload));
            using (MemoryStream payloadStream = new MemoryStream())
            {
                payloadSerializer.Serialize(payloadStream, payload);
                plaintext = payloadStream.ToArray();
            }

            byte[] contentKey = RandomNumberGenerator.GetBytes(AesKeySize);
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
            byte[] ciphertext = new byte[plaintext.Length];
            byte[] tag = new byte[TagSize];
            byte[] wrappedKey = Array.Empty<byte>();
            byte[] associatedData = BuildAssociatedData(actualFingerprint);

            try
            {
                using RSA recipientRsa = RSA.Create();
                recipientRsa.ImportSubjectPublicKeyInfo(recipientPublicKeySpki, out int bytesRead);
                if (bytesRead != recipientPublicKeySpki.Length || recipientRsa.KeySize < MinimumRsaKeySize)
                    throw new CryptographicException("The receiver RSA public key is invalid.");

                wrappedKey = recipientRsa.Encrypt(contentKey, RSAEncryptionPadding.OaepSHA256);

                using (AesGcm aes = new AesGcm(contentKey, TagSize))
                {
                    aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
                }

                return new EncryptedPackageEnvelope
                {
                    MagicNumber = EnvelopeMagicNumber,
                    RecipientPackageKeyFingerprint = actualFingerprint,
                    WrappedContentKey = wrappedKey,
                    Nonce = nonce,
                    Ciphertext = ciphertext,
                    AuthenticationTag = tag
                };
            }
            finally
            {
                CryptographicOperations.ZeroMemory(contentKey);
                CryptographicOperations.ZeroMemory(plaintext);
                CryptographicOperations.ZeroMemory(associatedData);
            }
        }

        public static EncryptedPackageEnvelope ReadEnvelope(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml))
                throw new InvalidDataException("The selected file is empty.");

            XmlSerializer serializer = new XmlSerializer(typeof(EncryptedPackageEnvelope));
            using StringReader stringReader = new StringReader(xml);
            using XmlReader xmlReader = XmlReader.Create(stringReader, SafeXmlSettings());
            return serializer.Deserialize(xmlReader) as EncryptedPackageEnvelope
                ?? throw new InvalidDataException("The encrypted package envelope is invalid.");
        }

        public static EnochianPayload DecryptPayload(string envelopeXml, byte[] recipientPrivateKeyPkcs8)
        {
            if (recipientPrivateKeyPkcs8 == null || recipientPrivateKeyPkcs8.Length == 0)
                throw new ArgumentException("The receiver's local package private key is unavailable.", nameof(recipientPrivateKeyPkcs8));

            EncryptedPackageEnvelope envelope = ReadEnvelope(envelopeXml);
            if (!string.Equals(envelope.MagicNumber, EnvelopeMagicNumber, StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    "This package uses an older passphrase-protected format or an unsupported version. Re-export it using the updated sender application.");
            }

            if (string.IsNullOrWhiteSpace(envelope.RecipientPackageKeyFingerprint) ||
                envelope.WrappedContentKey == null || envelope.WrappedContentKey.Length == 0 ||
                envelope.Nonce == null || envelope.Nonce.Length != NonceSize ||
                envelope.AuthenticationTag == null || envelope.AuthenticationTag.Length != TagSize ||
                envelope.Ciphertext == null || envelope.Ciphertext.Length == 0)
            {
                throw new InvalidDataException("The encrypted package is incomplete or damaged.");
            }

            byte[] contentKey = Array.Empty<byte>();
            byte[] plaintext = new byte[envelope.Ciphertext.Length];
            byte[] associatedData = BuildAssociatedData(envelope.RecipientPackageKeyFingerprint);
            try
            {
                using RSA recipientRsa = RSA.Create();
                recipientRsa.ImportPkcs8PrivateKey(recipientPrivateKeyPkcs8, out int privateBytesRead);
                if (privateBytesRead != recipientPrivateKeyPkcs8.Length || recipientRsa.KeySize < MinimumRsaKeySize)
                    throw new CryptographicException("The locally stored receiver package private key is invalid.");

                byte[] localPublicKey = recipientRsa.ExportSubjectPublicKeyInfo();
                string localFingerprint = CreatePackageKeyFingerprint(localPublicKey);
                if (!FixedTimeHexEquals(localFingerprint, envelope.RecipientPackageKeyFingerprint))
                    throw new CryptographicException("This package was encrypted for a different receiver identity.");

                contentKey = recipientRsa.Decrypt(envelope.WrappedContentKey, RSAEncryptionPadding.OaepSHA256);
                if (contentKey.Length != AesKeySize)
                    throw new CryptographicException("The recovered package-encryption key has an invalid length.");

                using (AesGcm aes = new AesGcm(contentKey, TagSize))
                {
                    aes.Decrypt(
                        envelope.Nonce,
                        envelope.Ciphertext,
                        envelope.AuthenticationTag,
                        plaintext,
                        associatedData);
                }

                XmlSerializer payloadSerializer = new XmlSerializer(typeof(EnochianPayload));
                using MemoryStream payloadStream = new MemoryStream(plaintext, writable: false);
                using XmlReader payloadReader = XmlReader.Create(payloadStream, SafeXmlSettings());
                EnochianPayload payload = payloadSerializer.Deserialize(payloadReader) as EnochianPayload
                    ?? throw new InvalidDataException("The decrypted payload is invalid.");

                if (!string.Equals(payload.MagicNumber, PayloadMagic, StringComparison.Ordinal))
                    throw new InvalidDataException("The decrypted payload version is not supported.");

                // Defense in depth: private key material is never accepted from a package.
                payload.ReceiverPrivateVector = null;
                return payload;
            }
            finally
            {
                if (contentKey.Length > 0)
                    CryptographicOperations.ZeroMemory(contentKey);
                CryptographicOperations.ZeroMemory(plaintext);
                CryptographicOperations.ZeroMemory(associatedData);
            }
        }

        public static void WriteEnvelope(string path, EncryptedPackageEnvelope envelope)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A file path is required.", nameof(path));
            if (envelope == null)
                throw new ArgumentNullException(nameof(envelope));

            XmlSerializer serializer = new XmlSerializer(typeof(EncryptedPackageEnvelope));
            XmlWriterSettings settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                Indent = true
            };

            using FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            using XmlWriter writer = XmlWriter.Create(stream, settings);
            serializer.Serialize(writer, envelope);
        }

        private static byte[] BuildAssociatedData(string fingerprint)
        {
            return Encoding.UTF8.GetBytes(EnvelopeMagicNumber + "|RSA-OAEP-SHA256|AES-256-GCM|" + fingerprint);
        }

        private static bool FixedTimeHexEquals(string expectedHex, string actualHex)
        {
            try
            {
                byte[] expected = Convert.FromHexString(expectedHex);
                byte[] actual = Convert.FromHexString(actualHex);
                return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        private static XmlReaderSettings SafeXmlSettings()
        {
            return new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 256L * 1024L * 1024L,
                IgnoreComments = true
            };
        }
    }
}
