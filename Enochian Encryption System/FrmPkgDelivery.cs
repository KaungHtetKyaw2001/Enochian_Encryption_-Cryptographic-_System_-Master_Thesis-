using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    public partial class FrmPkgDelivery : Form
    {
        private EnochianPayload? _loadedPayload;

        public FrmPkgDelivery()
        {
            InitializeComponent();
        }

        private void btnLoad_Click(object sender, EventArgs e)
        {
            using OpenFileDialog openDialog = new OpenFileDialog
            {
                Filter = "Encrypted Enochian Package (*.enc)|*.enc",
                Title = "Open Authenticated Encrypted Package",
                CheckFileExists = true,
                Multiselect = false
            };

            if (openDialog.ShowDialog(this) != DialogResult.OK)
                return;

            _loadedPayload = null;
            btnConfirm.Enabled = false;

            GlobalSession.ResetDecryptionMetrics();
            MetricProbe probe = new MetricProbe(false);
            Stopwatch stopwatch = Stopwatch.StartNew();

            try
            {
                FileInfo fileInfo = new FileInfo(openDialog.FileName);
                if (fileInfo.Length <= 0 || fileInfo.Length > 256L * 1024L * 1024L)
                    throw new InvalidDataException("The selected package is empty or exceeds the 256 MB import limit.");

                string envelopeXml = File.ReadAllText(openDialog.FileName);
                if (!ReceiverKeyStore.TryLoadPackageEncryptionPrivateKey(out byte[] packagePrivateKeyPkcs8, out string packageKeyError))
                    throw new InvalidOperationException(packageKeyError);

                try
                {
                    _loadedPayload = PackageCrypto.DecryptPayload(envelopeXml, packagePrivateKeyPkcs8);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(packagePrivateKeyPkcs8);
                }

                if (_loadedPayload.ShuffledDeck == null || _loadedPayload.SessionVector == null ||
                    _loadedPayload.SessionVector.Length != 3)
                {
                    throw new InvalidDataException("The decrypted package is missing required matrix or session data.");
                }

                // Exact-recovery fields must be present in the authenticated payload.
                // Older package exports omitted them when FrmTransmission rebuilt
                // the payload, so reject those packages here with a useful message.
                if (_loadedPayload.EncodedCharacterCount <= 0 ||
                    _loadedPayload.RecoveryEvents == null ||
                    _loadedPayload.LowercaseLetterPositions == null)
                {
                    throw new InvalidDataException(
                        "This package is missing exact plaintext-recovery metadata. Re-export it using the corrected application after completing Plaintext Preparation and Packaging.");
                }

                long matrixCapacity = 0;
                foreach (SerializableMatrix matrix in _loadedPayload.ShuffledDeck)
                {
                    if (matrix == null || matrix.Rows <= 0 || matrix.Cols <= 0)
                        throw new InvalidDataException("The package contains an invalid matrix block.");
                    matrixCapacity += (long)matrix.Rows * matrix.Cols;
                }

                if (_loadedPayload.EncodedCharacterCount > matrixCapacity)
                {
                    throw new InvalidDataException(
                        "The package's exact character count exceeds its matrix capacity. Re-encrypt and export the message again.");
                }

                if (!ReceiverKeyStore.TryLoad(
                    out int[] localPrivateVector,
                    out int[] localPublicVector,
                    out int localModulus,
                    out int localMultiplier,
                    out string keyStoreError))
                {
                    throw new InvalidOperationException(keyStoreError);
                }

                string localFingerprint = ReceiverPublicKeyFile.CreateFingerprint(
                    localPublicVector, localModulus, localMultiplier);

                if (_loadedPayload.ReceiverModulus != localModulus ||
                    _loadedPayload.ReceiverMultiplier != localMultiplier ||
                    string.IsNullOrWhiteSpace(_loadedPayload.ReceiverKeyFingerprint) ||
                    !string.Equals(_loadedPayload.ReceiverKeyFingerprint, localFingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "This package was prepared for a different receiver identity. The locally protected private key does not match the receiver public-key fingerprint authenticated inside the package.");
                }

                // The file has been authenticated and its metadata/key compatibility
                // checked. Now clear any previous receiver run before installing this package.
                GlobalSession.BeginNewDecryptionWorkflow();

                // Load private material only on the receiver computer from its local DPAPI store.
                GlobalSession.ReceiverPrivateVector = (int[])localPrivateVector.Clone();
                GlobalSession.ReceiverPublicKey = (int[])localPublicVector.Clone();
                GlobalSession.ReceiverModulus = localModulus;
                GlobalSession.ReceiverMultiplier = localMultiplier;
                GlobalSession.ReceiverKeyFingerprint = localFingerprint;
                GlobalSession.ReceiverPrivateKeyLoaded = true;
                GlobalSession.ReceiverKeyLoaded = false;

                txtSenderID.Text = _loadedPayload.SenderID ?? string.Empty;
                txtTimestamp.Text = _loadedPayload.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                label3.Text = "Header ID";
                txtChecksum.Text = _loadedPayload.TargetHashID.ToString();
                lblStatus.Text = "PACKAGE INTEGRITY VERIFIED";
                lblStatus.ForeColor = Color.Green;

                GlobalSession.ShuffledDeck = new List<int[,]>();
                foreach (SerializableMatrix wrapper in _loadedPayload.ShuffledDeck)
                {
                    if (wrapper == null)
                        throw new InvalidDataException("The package contains an invalid matrix entry.");
                    GlobalSession.ShuffledDeck.Add(wrapper.ToMatrix());
                }

                GlobalSession.ShuffledTags = _loadedPayload.ShuffledTags ?? new List<string>();
                GlobalSession.ReferenceHashList = _loadedPayload.ReferenceHashList ?? new List<string>();
                GlobalSession.MatrixSize = _loadedPayload.MatrixSize;
                GlobalSession.LorentzIterations = _loadedPayload.IterationCount;
                GlobalSession.SignatureTargetHash = _loadedPayload.TargetHashID;
                GlobalSession.FinalPayload = _loadedPayload;
                GlobalSession.SessionVector = (int[])_loadedPayload.SessionVector.Clone();
                GlobalSession.C1 = _loadedPayload.ShiftC1;
                GlobalSession.C2 = _loadedPayload.ShiftC2;
                GlobalSession.LorentzInt1 = _loadedPayload.LorentzInt1;
                GlobalSession.LorentzInt2 = _loadedPayload.LorentzInt2;
                GlobalSession.LorentzInt3 = _loadedPayload.LorentzInt3;
                GlobalSession.SenderPublicVector = _loadedPayload.SenderPublicVector;
                GlobalSession.SenderModulus = _loadedPayload.SenderModulus;
                GlobalSession.SenderMultiplier = _loadedPayload.SenderMultiplier;

                // Preview only the authenticated outer envelope status. Never display plaintext payload XML.
                rtbPreview.Text =
                    "ENOCHIAN ENCRYPTED PACKAGE\r\n" +
                    "--------------------------\r\n" +
                    $"Header ID: {_loadedPayload.TargetHashID}\r\n" +
                    "Integrity check: Valid\r\n" +
                    "Receiver private key: loaded from local protected storage\r\n" +
                    "Protected session data: loaded into application memory\r\n" +
                    "Plaintext payload: not displayed";

                stopwatch.Stop();
                probe.StopAndAccumulate();
                GlobalSession.LogDecTime("Decryption Step 1: Authenticated Package Delivery", stopwatch.Elapsed.TotalMilliseconds);

                MessageBox.Show(
                    "Package decrypted and integrity verification passed. No passphrase was required.\n\n" +
                    $"Header ID: {_loadedPayload.TargetHashID}\n" +
                    $"Reference tags: {GlobalSession.ReferenceHashList.Count}\n" +
                    $"Matrix blocks: {GlobalSession.ShuffledDeck.Count}\n\n" +
                    "The receiver private key was loaded locally and was not read from the package.",
                    "Package Loaded",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                btnConfirm.Enabled = true;
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                stopwatch.Stop();
                MessageBox.Show(
                    "Package authentication failed. The receiver key may not match this package, or the package may have been modified or corrupted.",
                    "Package Authentication Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                lblStatus.Text = "AUTHENTICATION FAILED";
                lblStatus.ForeColor = Color.Red;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                MessageBox.Show("Package Load Error: " + ex.Message, "Package Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                lblStatus.Text = "PACKAGE REJECTED";
                lblStatus.ForeColor = Color.Red;
            }
        }

        private void btnConfirm_Click(object sender, EventArgs e)
        {
            if (_loadedPayload == null)
                return;

            GlobalSession.DecStep1_Done = true;
            Close();
        }
    }
}
