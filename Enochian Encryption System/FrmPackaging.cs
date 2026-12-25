using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace Enochian_Encryption_System
{
    public partial class FrmPackaging : Form
    {
        private EnochianPayload _finalPayload;

        public FrmPackaging() { InitializeComponent(); }

        private void FrmPackaging_Load(object sender, EventArgs e)
        {
            if (!GlobalSession.Step13_Done)
            {
                MessageBox.Show("Please complete Step 13 (Deck Creation) first.", "Access Denied");
                this.Close();
                return;
            }
            int deckCount = GlobalSession.ShuffledDeck != null ? GlobalSession.ShuffledDeck.Count : 0;
            int tagCount = GlobalSession.ShuffledTags != null ? GlobalSession.ShuffledTags.Count : 0;

            lblTagCount.Text = $"Number of tags: {tagCount} Integrity Tags Generated";
            lblHeader.Text = $"Header ID: {GlobalSession.EncryptedHeader}";
            lblDeckCount.Text = $"Deck Content: {deckCount} Blocks";
            txtSenderID.Text = "Thesis_Demo_User";
        }

        private void btnAssemble_Click(object sender, EventArgs e)
        {
            GlobalSession.ResetEncryptionMetrics(); // <--- RESET BUCKETS
            MetricProbe probe = new MetricProbe(true); // <--- START MEASURING

            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                if (GlobalSession.EncodedCharacterCount <= 0 ||
                    GlobalSession.RecoveryEvents == null ||
                    GlobalSession.LowercaseLetterPositions == null)
                {
                    throw new InvalidOperationException(
                        "Exact plaintext-recovery metadata is missing. Restart Plaintext Preparation and process the message again.");
                }

                // 1. Convert Integer Matrices
                List<SerializableMatrix> safeDeck = new List<SerializableMatrix>();
                if (GlobalSession.ShuffledDeck != null)
                {
                    foreach (int[,] matrix in GlobalSession.ShuffledDeck)
                        safeDeck.Add(new SerializableMatrix(matrix));
                }

                // 2. Convert Marker Matrices (Strings)
                List<SerializableStringMatrix> safeMarkers = new List<SerializableStringMatrix>();
                if (GlobalSession.MarkerMatrices != null)
                {
                    foreach (string[,] matrix in GlobalSession.MarkerMatrices)
                        safeMarkers.Add(new SerializableStringMatrix(matrix));
                }

                _finalPayload = new EnochianPayload
                {
                    MagicNumber = "ENOCHIAN_SECURE_V1",
                    Timestamp = DateTime.Now,
                    SenderID = txtSenderID.Text,
                    FileType = "ENOCHIAN_XML",
                    SessionVector = GlobalSession.SessionVector ?? new int[0],
                    MatrixSize = GlobalSession.MatrixSize,
                    TargetHashID = GlobalSession.EncryptedHeader,

                    ShuffledDeck = safeDeck,
                    MarkerData = safeMarkers,
                    ShuffledTags = GlobalSession.ShuffledTags ?? new List<string>(),

                    ShiftC1 = GlobalSession.C1,
                    ShiftC2 = GlobalSession.C2,

                    // [FIXED] Now this field exists in the class definition above
                    FormattingData = GlobalSession.RemovedSpecialChars ?? new List<CharMarker>(),
                    EncodedCharacterCount = GlobalSession.EncodedCharacterCount,
                    RecoveryEvents = GlobalSession.RecoveryEvents ?? new List<PlaintextRecoveryEvent>(),
                    LowercaseLetterPositions = GlobalSession.LowercaseLetterPositions ?? new List<int>(),

                    // The receiver private vector is deliberately not placed in the payload.
                    ReceiverModulus = GlobalSession.ReceiverModulus,
                    ReceiverMultiplier = GlobalSession.ReceiverMultiplier,

                    SenderPublicVector = GlobalSession.SenderPublicVector,
                    SenderModulus = GlobalSession.SenderModulus,
                    SenderMultiplier = GlobalSession.SenderMultiplier,

                    LorentzInt1 = GlobalSession.LorentzInt1,
                    LorentzInt2 = GlobalSession.LorentzInt2,
                    LorentzInt3 = GlobalSession.LorentzInt3,
                    DigitalSignatureString = "[PENDING]",
                    PackageChecksum = "CHECKING..."
                };

                // Do not display a plaintext XML dump containing session seeds or vectors.
                // The full payload is protected with AES-GCM during Step 16 export.
                txtPreview.Text =
                    "Payload prepared for authenticated encryption.\r\n\r\n" +
                    $"Matrices: {safeDeck.Count}\r\n" +
                    $"Marker maps: {safeMarkers.Count}\r\n" +
                    $"Formatting markers: {_finalPayload.FormattingData?.Count ?? 0}\r\n" +
                    "Receiver private key: stored locally (not included).\r\n" +
                    "Session vector and Lorentz seeds: encrypted before transmission.";

                GlobalSession.SignatureTargetHash = GlobalSession.EncryptedHeader;
                GlobalSession.FinalPayload = _finalPayload;
                GlobalSession.Step14_Done = true;

                sw.Stop();
                probe.StopAndAccumulate(); // <--- ADD TO TOTAL
                GlobalSession.LogEncTime("Step 14: Packaging", sw.Elapsed.TotalMilliseconds);

                // Confirm formatting data count
                int fmtCount = _finalPayload.FormattingData != null ? _finalPayload.FormattingData.Count : 0;

                MessageBox.Show($"Packaging Complete!\n\n" +
                                $"Payload: {safeDeck.Count} Matrices\n" +
                                $"Markers: {safeMarkers.Count} Maps\n" +
                                $"Formatting: {fmtCount} Chars Saved\n" +
                                $"Time: {sw.Elapsed.TotalMilliseconds:F4} ms");
            }
            catch (Exception ex)
            {
                sw.Stop();
                MessageBox.Show("Packaging Error: " + ex.Message);
            }
        }

        private void btnConfirm_Click(object sender, EventArgs e) { this.Close(); }
    }
}