using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Diagnostics;

namespace Enochian_Encryption_System
{
    public partial class FrmPlaintextCleaning : Form
    {
        private List<CharMarker> _tempRemovedMap = new List<CharMarker>();
        private string _tempCleanedText = "";
        public FrmPlaintextCleaning()
        {
            InitializeComponent();
        }

        private void FrmPlaintextCleaning_Load(object sender, EventArgs e)
        {
            // STRICT CHECK: Is Step 3 Done?
            if (!GlobalSession.Step3_Done)
            {
                MessageBox.Show("Sequence Error: Step 3 (Plaintext Prep) is not finished.",
                                "Access Denied", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                this.Close();
                return;
            }

            // Load Input from Step 3
            txtInput.Text = GlobalSession.PreProcessedText;

            // Setup Grid View columns
            gridRemoved.ColumnCount = 2;
            gridRemoved.Columns[0].Name = "Original Index";
            gridRemoved.Columns[1].Name = "Character";
            gridRemoved.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }

        private void btnClean_Click(object sender, EventArgs e)
        {
            GlobalSession.ResetEncryptionMetrics(); // <--- RESET BUCKETS
            MetricProbe probe = new MetricProbe(true); // <--- START MEASURING

            // 1. START TIMER
            Stopwatch sw = Stopwatch.StartNew();

            string source = txtInput.Text;
            StringBuilder sbClean = new StringBuilder();
            _tempRemovedMap.Clear();
            gridRemoved.Rows.Clear();

            // 2. ITERATE AND FILTER
            for (int i = 0; i < source.Length; i++)
            {
                char c = source[i];

                // Check if it is a valid English Letter (A-Z or a-z)
                if (IsAsciiLetter(c))
                {
                    // Keep only the A-Z alphabet supported by the Enochian mapping.
                    sbClean.Append(char.ToUpperInvariant(c));
                }
                else
                {
                    // It is a space, symbol, or punctuation -> REMOVE & TRACK
                    // We save the 'i' (original index) so we can put it back later
                    CharMarker marker = new CharMarker { Index = i, Character = c };
                    _tempRemovedMap.Add(marker);
                }
            }

            _tempCleanedText = sbClean.ToString();

            // 3. STOP TIMER
            sw.Stop();
            probe.StopAndAccumulate(); // <--- ADD TO TOTAL

            // 4. UPDATE UI
            txtOutput.Text = _tempCleanedText;

            // Populate Grid (Show first 100 items only to prevent lag if text is huge)
            foreach (var item in _tempRemovedMap)
            {
                if (gridRemoved.Rows.Count < 100)
                    gridRemoved.Rows.Add(item.Index, $"'{item.Character}'");
            }
            if (_tempRemovedMap.Count > 100)
                gridRemoved.Rows.Add("...", "... more ...");

            // Log Time immediately (Requirement)
            GlobalSession.LogEncTime("Step 4: Cleaning", sw.Elapsed.TotalMilliseconds);

            btnConfirm.Enabled = true;
            MessageBox.Show($"Cleaning Complete.\nRemoved {_tempRemovedMap.Count} symbols.\nTime: {sw.Elapsed.TotalMilliseconds:F4} ms", "Success");
        }

        private void btnConfirm_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(GlobalSession.ExpectedEncodedText) ||
                !string.Equals(_tempCleanedText, GlobalSession.ExpectedEncodedText, StringComparison.Ordinal))
            {
                MessageBox.Show(
                    "The cleaned text no longer matches the prepared message. Return to Plaintext Preparation and process the original input again.",
                    "Plaintext Integrity Check Failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            GlobalSession.EncodedCharacterCount = _tempCleanedText.Length;
            GlobalSession.CleanedText = _tempCleanedText;
            GlobalSession.RemovedSpecialChars = _tempRemovedMap;
            GlobalSession.Step4_Done = true;
            
            this.Close();
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }
    }
}
