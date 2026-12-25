using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    public partial class FrmTransmission : Form
    {
        public FrmTransmission()
        {
            InitializeComponent();
        }

        private void FrmTransmission_Load(object sender, EventArgs e)
        {
            if (!GlobalSession.Step15_Done)
            {
                MessageBox.Show("Sequence Error: Step 15 (Digital Signature) is not complete.", "Access Denied");
                Close();
                return;
            }

            lblHeaderStatus.Text = $"Header ID: {GlobalSession.SignatureTargetHash} (Locked)";
            lblDeckStatus.Text = $"Payload: {GlobalSession.ShuffledDeck?.Count ?? 0} Matrix Cards (Shuffled)";
            string signature = GlobalSession.FinalPayload?.DigitalSignatureString ?? "PENDING";
            lblSigStatus.Text = $"Signature: {signature} (Attached)";
            txtChecksum.Text = GlobalSession.SignatureTargetHash.ToString();
            lblFileStatus.Text = "Ready for Encrypted Export";
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            btnExport.Enabled = false;
            lstLog.Items.Clear();

            try
            {
                EnochianPayload payloadSource = GlobalSession.FinalPayload
                    ?? throw new InvalidOperationException("The assembled payload is missing. Complete Step 14 first.");

                // Step 16 creates a fresh transport payload. Ensure the Step 3
                // recovery metadata exists before copying it into that payload.
                if (payloadSource.EncodedCharacterCount <= 0 ||
                    payloadSource.RecoveryEvents == null ||
                    payloadSource.LowercaseLetterPositions == null)
                {
                    throw new InvalidOperationException(
                        "Exact plaintext-recovery data is missing from the assembled payload. Return to Plaintext Preparation, process the message again, and complete packaging before exporting.");
                }

                // This code runs on the SENDER computer. It must use only the
                // receiver's public-key document and must never open the local
                // receiver private-key store.
                if (!GlobalSession.ReceiverKeyLoaded ||
                    GlobalSession.ReceiverPublicKey == null ||
                    GlobalSession.ReceiverPublicKey.Length != 3 ||
                    string.IsNullOrWhiteSpace(GlobalSession.ReceiverKeyFingerprint) ||
                    GlobalSession.ReceiverPackageEncryptionPublicKey == null ||
                    GlobalSession.ReceiverPackageEncryptionPublicKey.Length == 0 ||
                    string.IsNullOrWhiteSpace(GlobalSession.ReceiverPackageKeyFingerprint))
                {
                    throw new InvalidOperationException(
                        "Import the intended receiver's .enopub public-key file before completing key encapsulation and transmission.");
                }

                ReceiverPublicKeyFile.ValidatePublicKey(
                    GlobalSession.ReceiverPublicKey,
                    GlobalSession.ReceiverModulus,
                    GlobalSession.ReceiverMultiplier);

                string calculatedFingerprint = ReceiverPublicKeyFile.CreateFingerprint(
                    GlobalSession.ReceiverPublicKey,
                    GlobalSession.ReceiverModulus,
                    GlobalSession.ReceiverMultiplier);

                if (!string.Equals(calculatedFingerprint, GlobalSession.ReceiverKeyFingerprint, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The selected receiver public-key parameters do not match their fingerprint. Re-import the .enopub file.");

                string packageKeyFingerprint = PackageCrypto.CreatePackageKeyFingerprint(
                    GlobalSession.ReceiverPackageEncryptionPublicKey);
                if (!string.Equals(packageKeyFingerprint, GlobalSession.ReceiverPackageKeyFingerprint, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The receiver package-encryption public key does not match its fingerprint. Re-import the receiver's updated .enopub file.");

                using SaveFileDialog saveDialog = new SaveFileDialog
                {
                    Filter = "Encrypted Enochian Package (*.enc)|*.enc",
                    FileName = $"SECURE_PACKAGE_{DateTime.Now:yyyyMMdd_HHmmss}.enc",
                    Title = "Export Authenticated Encrypted Package",
                    AddExtension = true,
                    DefaultExt = "enc",
                    OverwritePrompt = true
                };

                if (saveDialog.ShowDialog(this) != DialogResult.OK)
                {
                    btnExport.Enabled = true;
                    return;
                }

                Stopwatch stopwatch = Stopwatch.StartNew();
                GlobalSession.ResetEncryptionMetrics();
                MetricProbe probe = new MetricProbe(true);
                AddLog("Preparing authenticated package encryption...");

                List<SerializableMatrix> safeDeck = new List<SerializableMatrix>();
                if (GlobalSession.ShuffledDeck != null)
                {
                    foreach (int[,] matrix in GlobalSession.ShuffledDeck)
                        safeDeck.Add(new SerializableMatrix(matrix));
                }

                List<SerializableStringMatrix> markerData = payloadSource.MarkerData;
                if (markerData == null && GlobalSession.MarkerMatrices != null)
                {
                    markerData = new List<SerializableStringMatrix>();
                    foreach (string[,] matrix in GlobalSession.MarkerMatrices)
                        markerData.Add(new SerializableStringMatrix(matrix));
                }

                List<CharMarker> formattingData = payloadSource.FormattingData
                    ?? GlobalSession.RemovedSpecialChars
                    ?? new List<CharMarker>();

                EnochianPayload package = new EnochianPayload
                {
                    MagicNumber = "ENOCHIAN_SECURE_V1",
                    Timestamp = DateTime.UtcNow,
                    SenderID = txtSenderName.Text,
                    FileType = "ENOCHIAN_HYBRID_AEAD_XML",
                    MatrixSize = GlobalSession.MatrixSize,
                    TargetHashID = GlobalSession.SignatureTargetHash,
                    IterationCount = GlobalSession.LorentzIterations,

                    ShuffledDeck = safeDeck,
                    ShuffledTags = GlobalSession.ShuffledTags == null
                        ? new List<string>()
                        : new List<string>(GlobalSession.ShuffledTags),
                    MarkerData = markerData,
                    FormattingData = formattingData,
                    // Carry Step 3 exact-recovery metadata into the newly-created
                    // export payload. Without these assignments, the recipient
                    // receives EncodedCharacterCount = 0 and cannot remove padding.
                    EncodedCharacterCount = payloadSource.EncodedCharacterCount,
                    RecoveryEvents = new List<PlaintextRecoveryEvent>(payloadSource.RecoveryEvents),
                    LowercaseLetterPositions = new List<int>(payloadSource.LowercaseLetterPositions),
                    ReferenceHashList = GlobalSession.ReferenceHashList == null
                        ? new List<string>()
                        : new List<string>(GlobalSession.ReferenceHashList),

                    ShiftC1 = payloadSource.ShiftC1 != 0 ? payloadSource.ShiftC1 : GlobalSession.C1,
                    ShiftC2 = payloadSource.ShiftC2 != 0 ? payloadSource.ShiftC2 : GlobalSession.C2,
                    SessionVector = payloadSource.SessionVector ?? GlobalSession.SessionVector,

                    // Public receiver parameters and fingerprint only.
                    // No receiver private vector is available in the sender process.
                    ReceiverModulus = GlobalSession.ReceiverModulus,
                    ReceiverMultiplier = GlobalSession.ReceiverMultiplier,
                    ReceiverKeyFingerprint = GlobalSession.ReceiverKeyFingerprint,

                    SenderPublicVector = payloadSource.SenderPublicVector ?? GlobalSession.SenderPublicVector,
                    SenderModulus = payloadSource.SenderModulus > 0 ? payloadSource.SenderModulus : GlobalSession.SenderModulus,
                    SenderMultiplier = payloadSource.SenderMultiplier > 0 ? payloadSource.SenderMultiplier : GlobalSession.SenderMultiplier,

                    LorentzInt1 = GlobalSession.LorentzInt1,
                    LorentzInt2 = GlobalSession.LorentzInt2,
                    LorentzInt3 = GlobalSession.LorentzInt3,
                    DigitalSignatureString = payloadSource.DigitalSignatureString ?? "[UNSIGNED]",
                    PackageChecksum = GlobalSession.SignatureTargetHash.ToString(),
                    FinalPackageHash = GlobalSession.SignatureTargetHash.ToString()
                };

                if (package.SessionVector == null || package.SessionVector.Length != 3)
                    throw new InvalidOperationException("The session vector is missing or invalid.");
                if (package.SenderPublicVector == null || package.SenderPublicVector.Length < 3 ||
                    package.SenderModulus <= 0 || package.SenderMultiplier <= 0)
                    throw new InvalidOperationException("The sender signature public parameters are incomplete.");
                if (package.LorentzInt1 == 0 || package.LorentzInt2 == 0 || package.LorentzInt3 == 0)
                    throw new InvalidOperationException("One or more Lorentz seed values are missing.");

                // Defensive: do not leave receiver private material on the serializable payload.
                package.ReceiverPrivateVector = null;

                AddLog($"Header ID: {package.TargetHashID}");
                AddLog($"Matrices: {safeDeck.Count}; formatting markers: {formattingData.Count}");
                AddLog("Receiver private key: not present on sender; only public-key parameters are used.");
                AddLog($"Receiver public-key fingerprint: {package.ReceiverKeyFingerprint}");
                AddLog("Session vector and Lorentz seed values: included only inside authenticated ciphertext.");

                EncryptedPackageEnvelope envelope = PackageCrypto.EncryptPayload(
                    package,
                    GlobalSession.ReceiverPackageEncryptionPublicKey,
                    GlobalSession.ReceiverPackageKeyFingerprint);
                PackageCrypto.WriteEnvelope(saveDialog.FileName, envelope);

                GlobalSession.FinalPayload = package;
                GlobalSession.Step16_Done = true;

                stopwatch.Stop();
                probe.StopAndAccumulate();
                GlobalSession.LogEncTime("Step 16: Authenticated Secure Transmission", stopwatch.Elapsed.TotalMilliseconds);

                txtFilePath.Text = saveDialog.FileName;
                lblFileStatus.Text = "Encrypted Export Complete";
                AddLog($"Encrypted package export completed in {stopwatch.Elapsed.TotalMilliseconds:F4} ms.");

                MessageBox.Show(
                    "Encrypted package generated successfully. Package integrity protection is enabled.\n\n" +
                    $"Location: {saveDialog.FileName}\n\n" +
                    "The .enc file contains encrypted payload data, not readable XML contents.\n" +
                    "The sender did not load or transmit the receiver private key. Only the receiver's public-key fingerprint and public parameters are associated with this package.\n\n" +
                    "The random package key is protected for the receiver using the receiver's imported public key. No shared passphrase is required.",
                    "Transmission Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                Close();
            }
            catch (CryptographicException)
            {
                MessageBox.Show(
                    "The package could not be encrypted for the selected receiver. Verify the imported public key and try again.",
                    "Encryption Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                btnExport.Enabled = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Export Error: " + ex.Message, "Export Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnExport.Enabled = true;
            }
        }

        private void AddLog(string message)
        {
            lstLog.Items.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
            if (lstLog.Items.Count > 0)
                lstLog.TopIndex = lstLog.Items.Count - 1;
        }
    }
}
