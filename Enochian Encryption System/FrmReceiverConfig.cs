using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    public partial class FrmReceiverConfig : Form
    {
        private int[]? _activePrivateVector;
        private int[]? _activePublicVector;
        private int _activeModulus;
        private int _activeMultiplier;
        private string _activeFingerprint = string.Empty;
        private byte[]? _activePackageEncryptionPublicKey;
        private bool _keySaved;

        private readonly Button _btnExportPublicKey;
        private readonly Button _btnResetIdentity;
        private readonly Label _lblIdentityStatus;

        public FrmReceiverConfig()
        {
            InitializeComponent();

            Text = "Receiver Identity — Key Generation and Export";
            groupBox1.Text = "Receiver Private Parameters (Stored Locally)";
            groupBox2.Text = "Receiver Public Key";

            txtPrivateKey.ReadOnly = true;
            txtModulo.ReadOnly = true;
            txtMultiplier.ReadOnly = true;
            txtPublicKeyResult.ReadOnly = true;

            // Public-key calculation and saving now occur as part of the Generate
            // button action. Keep the old Designer control hidden for compatibility.
            btnCalculate.Enabled = false;
            btnCalculate.Visible = false;

            groupBox2.Size = new Size(514, 118);

            _lblIdentityStatus = new Label
            {
                Name = "lblReceiverIdentityStatus",
                AutoSize = false,
                Location = new Point(15, 218),
                Size = new Size(483, 27),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.0F, FontStyle.Regular),
                ForeColor = Color.DarkSlateGray,
                Text = "Checking this computer's receiver identity..."
            };
            groupBox1.Controls.Add(_lblIdentityStatus);

            btnRandomize.Text = "Generate Private Key";
            btnRandomize.Location = new Point(15, 250);
            btnRandomize.Size = new Size(180, 30);
            btnRandomize.Enabled = false;

            _btnResetIdentity = new Button
            {
                Name = "btnResetReceiverIdentity",
                Text = "Reset Identity",
                Location = new Point(345, 250),
                Size = new Size(153, 29),
                Enabled = false,
                UseVisualStyleBackColor = true
            };
            _btnResetIdentity.Click += btnResetIdentity_Click;
            groupBox1.Controls.Add(_btnResetIdentity);

            _btnExportPublicKey = new Button
            {
                Name = "btnExportPublicKey",
                Text = "Export Public Key File...",
                Location = new Point(247, 74),
                Size = new Size(261, 29),
                Enabled = false,
                UseVisualStyleBackColor = true
            };
            _btnExportPublicKey.Click += btnExportPublicKey_Click;
            groupBox2.Controls.Add(_btnExportPublicKey);

            LoadExistingReceiverKey();
        }

        private void LoadExistingReceiverKey()
        {
            if (!ReceiverKeyStore.AnyIdentityStoreExists)
            {
                ClearLocalReceiverState();
                ClearDisplayedKey();
                _keySaved = false;
                btnRandomize.Enabled = true;
                btnRandomize.Text = "Generate Private Key";
                _btnExportPublicKey.Enabled = false;
                _btnResetIdentity.Enabled = false;
                _lblIdentityStatus.Text = "No receiver identity exists on this computer. Generate one when ready.";
                return;
            }

            if (!ReceiverKeyStore.TryLoad(
                out int[] privateVector,
                out int[] publicVector,
                out int modulus,
                out int multiplier,
                out string error))
            {
                // Do not silently replace an unreadable identity. Give the user an
                // explicit archive/reset action so the Generate button is not locked forever.
                ClearLocalReceiverState();
                ClearDisplayedKey();
                _keySaved = false;
                btnRandomize.Enabled = false;
                btnRandomize.Text = "Reset identity first";
                _btnExportPublicKey.Enabled = false;
                _btnResetIdentity.Enabled = true;
                _lblIdentityStatus.Text = "A local key file exists but cannot be opened. Reset will archive it before creating a new identity.";

                MessageBox.Show(
                    "A receiver-key file already exists, but Windows could not open it for this account.\n\n" +
                    error + "\n\nUse Reset Identity to archive the unreadable file. Then you can generate a new receiver key.",
                    "Receiver Identity Cannot Be Loaded",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            byte[] packagePublicKey;
            try
            {
                packagePublicKey = LoadOrCreatePackageEncryptionPublicKey();
            }
            catch (Exception ex)
            {
                ClearLocalReceiverState();
                ClearDisplayedKey();
                _keySaved = false;
                btnRandomize.Enabled = false;
                btnRandomize.Text = "Reset identity first";
                _btnExportPublicKey.Enabled = false;
                _btnResetIdentity.Enabled = true;
                _lblIdentityStatus.Text = "The local package private key could not be restored. Reset will archive the identity.";
                MessageBox.Show(
                    "The Enochian private key was found, but the package-encryption private key could not be restored.\n\n" +
                    ex.Message + "\n\nDo not delete the store manually. Use Reset Identity only if you intend to replace this receiver identity.",
                    "Receiver Package Key Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }
            SetActiveIdentity(privateVector, publicVector, modulus, multiplier, packagePublicKey);
            SetReceiverKeyInLocalProcess(privateVector, publicVector, modulus, multiplier, _activeFingerprint, packagePublicKey);
            _keySaved = true;

            txtPrivateKey.Text = string.Join(", ", privateVector);
            txtModulo.Text = modulus.ToString();
            txtMultiplier.Text = multiplier.ToString();
            txtPublicKeyResult.Text = "[" + string.Join(", ", publicVector) + "]";

            btnRandomize.Enabled = false;
            btnRandomize.Text = "Private Key Already Saved";
            btnCalculate.Enabled = false;
            _btnExportPublicKey.Enabled = true;
            _btnResetIdentity.Enabled = true;
            _lblIdentityStatus.Text = "Previously generated identity restored from this Windows user's protected local storage. It was not generated at startup.";
        }

        private void btnRandomize_Click(object sender, EventArgs e)
        {
            if (_keySaved || ReceiverKeyStore.AnyIdentityStoreExists)
            {
                MessageBox.Show(
                    "A receiver identity already exists. Export it, or explicitly select Reset Identity before generating a replacement.",
                    "Receiver Identity Already Exists",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                btnRandomize.Enabled = false;
                return;
            }

            GlobalSession.ResetDecryptionMetrics();
            MetricProbe probe = new MetricProbe(false);
            Stopwatch stopwatch = Stopwatch.StartNew();

            try
            {
                // A single explicit receiver click performs the entire workflow:
                // fresh private vector -> public parameters -> validation -> DPAPI save.
                int[] privateVector = GenerateFreshPrivateVector();
                int modulus = privateVector.Sum() + RandomNumberGenerator.GetInt32(5, 25);
                int multiplier = FindCoprime(modulus);
                if (multiplier <= 1 || ModInverse(multiplier, modulus) < 0)
                    throw new CryptographicException("A valid modular multiplier could not be generated.");

                int[] publicVector = new int[3];
                for (int i = 0; i < 3; i++)
                    publicVector[i] = (int)(((long)privateVector[i] * multiplier) % modulus);

                if (!ReceiverKeyStore.HasUniqueSubsetSums(privateVector))
                    throw new CryptographicException("The generated private vector has ambiguous subset sums.");

                ReceiverPublicKeyFile.ValidatePublicKey(publicVector, modulus, multiplier);
                string fingerprint = ReceiverPublicKeyFile.CreateFingerprint(publicVector, modulus, multiplier);

                byte[] packagePrivateKeyPkcs8;
                byte[] packagePublicKeySpki;
                using (RSA packageRsa = RSA.Create(3072))
                {
                    packagePrivateKeyPkcs8 = packageRsa.ExportPkcs8PrivateKey();
                    packagePublicKeySpki = packageRsa.ExportSubjectPublicKeyInfo();
                }

                // Store both receiver-only private components locally. If the custom
                // Enochian key save fails, archive the just-created RSA store as rollback.
                ReceiverKeyStore.SavePackageEncryptionPrivateKey(packagePrivateKeyPkcs8);
                try
                {
                    ReceiverKeyStore.Save(privateVector, publicVector, modulus, multiplier);
                }
                catch
                {
                    ReceiverKeyStore.ArchivePackageEncryptionKeyStore();
                    throw;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(packagePrivateKeyPkcs8);
                }

                SetActiveIdentity(privateVector, publicVector, modulus, multiplier, packagePublicKeySpki);
                SetReceiverKeyInLocalProcess(privateVector, publicVector, modulus, multiplier, fingerprint, packagePublicKeySpki);
                _keySaved = true;

                txtPrivateKey.Text = string.Join(", ", privateVector);
                txtModulo.Text = modulus.ToString();
                txtMultiplier.Text = multiplier.ToString();
                txtPublicKeyResult.Text = "[" + string.Join(", ", publicVector) + "]";

                // Lock generation after a fully generated and safely saved identity.
                btnRandomize.Enabled = false;
                btnRandomize.Text = "Private Key Generated — Locked";
                btnCalculate.Enabled = false;
                _btnExportPublicKey.Enabled = true;
                _btnResetIdentity.Enabled = true;
                _lblIdentityStatus.Text = "New receiver identity generated and saved locally. Export Public Key is now available.";

                stopwatch.Stop();
                probe.StopAndAccumulate();
                GlobalSession.LogDecTime("Receiver Key Generation", stopwatch.Elapsed.TotalMilliseconds);

                MessageBox.Show(
                    "A new receiver private vector was generated dynamically from the receiver's explicit action.\n\n" +
                    "The public vector, modulus, multiplier and fingerprint were calculated and the private key was saved locally using Windows DPAPI.\n\n" +
                    "The Generate button is now locked. You can export the public key immediately.",
                    "Receiver Identity Created",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                probe.StopAndAccumulate();
                _keySaved = false;
                btnRandomize.Enabled = !ReceiverKeyStore.AnyIdentityStoreExists;
                _btnExportPublicKey.Enabled = false;
                _lblIdentityStatus.Text = "Key generation or local saving failed. No new identity was accepted.";
                MessageBox.Show(
                    "Receiver key generation failed. The Generate button remains available only if no key was saved.\n\n" + ex.Message,
                    "Key Generation Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static byte[] LoadOrCreatePackageEncryptionPublicKey()
        {
            if (!ReceiverKeyStore.PackageEncryptionKeyExists)
            {
                // Upgrade an older locally generated Enochian identity by adding a
                // separate, dynamically generated RSA transport key. The existing
                // Enochian private vector is not replaced.
                using RSA rsa = RSA.Create(3072);
                byte[] privateKey = rsa.ExportPkcs8PrivateKey();
                try
                {
                    ReceiverKeyStore.SavePackageEncryptionPrivateKey(privateKey);
                    return rsa.ExportSubjectPublicKeyInfo();
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(privateKey);
                }
            }

            if (!ReceiverKeyStore.TryLoadPackageEncryptionPrivateKey(out byte[] savedPrivateKey, out string error))
                throw new CryptographicException(error);

            try
            {
                using RSA rsa = RSA.Create();
                rsa.ImportPkcs8PrivateKey(savedPrivateKey, out int bytesRead);
                if (bytesRead != savedPrivateKey.Length || rsa.KeySize < 2048)
                    throw new CryptographicException("The locally stored receiver package private key is invalid.");
                return rsa.ExportSubjectPublicKeyInfo();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(savedPrivateKey);
            }
        }

        private static int[] GenerateFreshPrivateVector()
        {
            // These are the original algorithm's permitted component bounds,
            // not an initialized vector. Every element is generated independently.
            const int minimumInclusive = 5;
            const int maximumExclusive = 20;

            for (int attempt = 0; attempt < 10000; attempt++)
            {
                int[] candidate = new int[3];
                for (int i = 0; i < candidate.Length; i++)
                    candidate[i] = RandomNumberGenerator.GetInt32(minimumInclusive, maximumExclusive);

                if (ReceiverKeyStore.HasUniqueSubsetSums(candidate))
                    return candidate;
            }

            throw new CryptographicException("Unable to generate a three-element private vector with unique subset sums.");
        }

        // Kept because the Designer still wires this legacy event. The Calculate
        // control is hidden; key derivation and persistence happen during Generate.
        private void BtnCalculate_Click(object sender, EventArgs e)
        {
            MessageBox.Show("Public-key calculation is now performed automatically when the receiver generates the private key.", "Automatic Public-Key Calculation");
        }

        private void btnExportPublicKey_Click(object sender, EventArgs e)
        {
            if (!_keySaved || _activePublicVector == null || _activeFingerprint.Length == 0)
            {
                MessageBox.Show("Generate or load a receiver identity first. The public-key export button becomes available after the local identity is ready.", "Public Key Not Ready");
                return;
            }

            using SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "Enochian Receiver Public Key (*.enopub)|*.enopub",
                DefaultExt = "enopub",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "Receiver_Public_Key.enopub",
                Title = "Export Receiver Public Key"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK)
                return;

            try
            {
                if (_activePackageEncryptionPublicKey == null || _activePackageEncryptionPublicKey.Length == 0)
                    throw new InvalidOperationException("The receiver package-encryption public key is unavailable. Reload or regenerate the receiver identity.");

                ReceiverPublicKeyFile.Save(
                    dialog.FileName,
                    _activePublicVector,
                    _activeModulus,
                    _activeMultiplier,
                    _activePackageEncryptionPublicKey);
                MessageBox.Show(
                    "Public key exported. The file contains the Enochian public parameters and an RSA package-encryption public key. It contains neither receiver private key.\n\n" +
                    "Transfer this .enopub file to the sender. Verify BOTH fingerprints through a trusted separate channel.\n\n" +
                    "Enochian public-key fingerprint:\n" + _activeFingerprint + "\n\n" +
                    "Package-encryption public-key fingerprint:\n" + ReceiverPublicKeyFile.CreatePackageKeyFingerprint(_activePackageEncryptionPublicKey),
                    "Public Key Exported",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Public-key export failed: " + ex.Message, "Export Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnResetIdentity_Click(object sender, EventArgs e)
        {
            DialogResult confirm = MessageBox.Show(
                "This will archive the current receiver identity and allow a new private vector to be generated.\n\n" +
                "Encrypted packages addressed to the old identity will still require the archived key to decrypt. Keep the backup file safe.\n\nContinue?",
                "Archive Receiver Identity?",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
                return;

            try
            {
                string? backupPath = ReceiverKeyStore.ArchiveExistingStore();
                ClearLocalReceiverState();
                ClearDisplayedKey();
                ClearActiveIdentity();
                _keySaved = false;

                btnRandomize.Enabled = true;
                btnRandomize.Text = "Generate Private Key";
                btnCalculate.Enabled = false;
                _btnExportPublicKey.Enabled = false;
                _btnResetIdentity.Enabled = false;
                _lblIdentityStatus.Text = "Previous identity archived. Generate a new receiver key when ready.";

                MessageBox.Show(
                    backupPath == null
                        ? "No existing key file was found. You can now generate a new receiver identity."
                        : "The previous protected key was archived. You can now generate a new receiver identity.\n\nBackup location:\n" + backupPath,
                    "Receiver Identity Reset",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("The existing receiver identity could not be archived. No new key was generated.\n\n" + ex.Message, "Identity Reset Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetActiveIdentity(int[] privateVector, int[] publicVector, int modulus, int multiplier, byte[] packageEncryptionPublicKeySpki)
        {
            _activePrivateVector = (int[])privateVector.Clone();
            _activePublicVector = (int[])publicVector.Clone();
            _activeModulus = modulus;
            _activeMultiplier = multiplier;
            _activeFingerprint = ReceiverPublicKeyFile.CreateFingerprint(publicVector, modulus, multiplier);
            _activePackageEncryptionPublicKey = (byte[])packageEncryptionPublicKeySpki.Clone();
        }

        private void ClearActiveIdentity()
        {
            _activePrivateVector = null;
            _activePublicVector = null;
            _activeModulus = 0;
            _activeMultiplier = 0;
            _activeFingerprint = string.Empty;
            _activePackageEncryptionPublicKey = null;
        }

        private void ClearDisplayedKey()
        {
            txtPrivateKey.Clear();
            txtModulo.Clear();
            txtMultiplier.Clear();
            txtPublicKeyResult.Clear();
        }

        private static void ClearLocalReceiverState()
        {
            GlobalSession.ReceiverPrivateVector = null;
            GlobalSession.ReceiverPublicKey = null;
            GlobalSession.ReceiverModulus = 0;
            GlobalSession.ReceiverMultiplier = 0;
            GlobalSession.ReceiverKeyFingerprint = string.Empty;
            GlobalSession.ReceiverPackageEncryptionPublicKey = Array.Empty<byte>();
            GlobalSession.ReceiverPackageKeyFingerprint = string.Empty;
            GlobalSession.ReceiverPrivateKeyLoaded = false;
            GlobalSession.ReceiverKeyLoaded = false;
        }

        private static void SetReceiverKeyInLocalProcess(int[] privateVector, int[] publicVector, int modulus, int multiplier, string fingerprint, byte[] packageEncryptionPublicKeySpki)
        {
            GlobalSession.ReceiverPrivateVector = (int[])privateVector.Clone();
            GlobalSession.ReceiverPublicKey = (int[])publicVector.Clone();
            GlobalSession.ReceiverModulus = modulus;
            GlobalSession.ReceiverMultiplier = multiplier;
            GlobalSession.ReceiverKeyFingerprint = fingerprint;
            GlobalSession.ReceiverPackageEncryptionPublicKey = (byte[])packageEncryptionPublicKeySpki.Clone();
            GlobalSession.ReceiverPackageKeyFingerprint = ReceiverPublicKeyFile.CreatePackageKeyFingerprint(packageEncryptionPublicKeySpki);
            GlobalSession.ReceiverPrivateKeyLoaded = true;
            GlobalSession.ReceiverKeyLoaded = false;
        }

        private static int FindCoprime(int modulus)
        {
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                int candidate = RandomNumberGenerator.GetInt32(2, modulus);
                if (GreatestCommonDivisor(candidate, modulus) == 1)
                    return candidate;
            }
            return -1;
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

        private static int ModInverse(int a, int modulus)
        {
            long t = 0, newT = 1, r = modulus, newR = a % modulus;
            while (newR != 0)
            {
                long quotient = r / newR;
                (t, newT) = (newT, t - quotient * newT);
                (r, newR) = (newR, r - quotient * newR);
            }
            if (r != 1)
                return -1;
            t %= modulus;
            if (t < 0)
                t += modulus;
            return (int)t;
        }
    }
}
