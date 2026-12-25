using System;
using System.IO;
using System.IO.Compression; // Required for DOCX
using System.Xml;            // Required for DOCX
using System.Text;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Diagnostics;    // For Stopwatchs


namespace Enochian_Encryption_System
{
    public partial class FrmPlaintextPrep : Form
    {
        private string _fileContent = "";
        private List<PlaintextRecoveryEvent> _pendingRecoveryEvents = new List<PlaintextRecoveryEvent>();
        private List<int> _pendingLowercaseLetterPositions = new List<int>();
        private string _expectedEncodedText = string.Empty;
        private string _processedRawInput = string.Empty;
        public FrmPlaintextPrep()
        {
            InitializeComponent();
        }

        private void FrmPlaintextPrep_Load(object sender, EventArgs e)
        {
            // STRICT CHECK: Is Step 2 Done?
            if (!GlobalSession.Step2_Done)
            {
                MessageBox.Show("Sequence Error: Step 2 is not finished.", "Access Denied");
                this.Close();
                return;
            }

            // Set Default State
            radManual.Checked = true;
            UpdateUIMode();
        }

        private void radManual_CheckedChanged(object sender, EventArgs e) => UpdateUIMode();
        private void radFile_CheckedChanged(object sender, EventArgs e) => UpdateUIMode();

        private void UpdateUIMode()
        {
            if (radManual.Checked)
            {
                pnlManual.Visible = true;
                pnlFile.Visible = false;
                txtManualInput.Enabled = true; // Unlock manual input
            }
            else
            {
                pnlManual.Visible = false;
                pnlFile.Visible = true;
            }

            // Reset confirmation button to force re-processing if they switch modes
            btnConfirm.Enabled = false;
            txtPreview.Clear();
        }
        private void ToggleInputMode()
        {
            pnlManual.Visible = radManual.Checked;
            pnlFile.Visible = radFile.Checked;
            txtPreview.Clear();
            btnConfirm.Enabled = false;
        }

        private void btnUpload_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Text/Word Files (*.txt;*.docx)|*.txt;*.docx";

                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    string ext = Path.GetExtension(ofd.FileName).ToLower();
                    try
                    {
                        if (ext == ".txt")
                        {
                            _fileContent = File.ReadAllText(ofd.FileName);
                        }
                        else if (ext == ".docx")
                        {
                            _fileContent = ReadDocxFile(ofd.FileName);
                        }

                        // VISUAL CONFIRMATION
                        lblFileName.Text = $"Selected: {Path.GetFileName(ofd.FileName)}";
                        lblFileName.ForeColor = System.Drawing.Color.Green;

                        // Debug check to ensure we actually got text
                        if (string.IsNullOrWhiteSpace(_fileContent))
                        {
                            MessageBox.Show("Warning: The file appears to be empty.");
                        }
                        else
                        {
                            MessageBox.Show("File loaded successfully into memory. Click 'Process' next.");
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Error reading file: " + ex.Message);
                        _fileContent = ""; // Reset on error
                        lblFileName.Text = "Error loading file";
                    }
                }
            }
        }

        private void btnProcess_Click(object sender, EventArgs e)
        {
            btnConfirm.Enabled = false;
            GlobalSession.ResetEncryptionMetrics(); // <--- RESET BUCKETS
            MetricProbe probe = new MetricProbe(true); // <--- START MEASURING

            Stopwatch sw = Stopwatch.StartNew();
            string rawInput = "";

            // EXPLICIT CHECK: Which mode are we in?
            if (radManual.Checked)
            {
                // Mode A: Manual Input
                rawInput = txtManualInput.Text;

                if (string.IsNullOrWhiteSpace(rawInput))
                {
                    MessageBox.Show("Manual Text Box is empty! Please type something.", "Missing Input");
                    return;
                }
            }
            else
            {
                // Mode B: File Input
                rawInput = _fileContent;

                if (string.IsNullOrWhiteSpace(rawInput))
                {
                    MessageBox.Show("No file content loaded! Please click 'Browse File' first.", "Missing Input");
                    return;
                }
            }

            // If we get here, 'rawInput' definitely has data.

            // Build compact metadata needed to restore the user's exact characters.
            // The original message itself is NOT copied into the encrypted package.
            PlaintextRecovery.BuildMetadata(
                rawInput,
                out _pendingRecoveryEvents,
                out _pendingLowercaseLetterPositions,
                out _expectedEncodedText);

            // Convert digits and decimal points to the existing English-word tokens.
            string processed = NumberConverter.ProcessText(rawInput);

            // Confirm that the existing processing stage and the recovery map describe
            // exactly the same A-Z stream before allowing the user to continue.
            string extractedEncodedText = PlaintextRecovery.ExtractAsciiLetters(processed);
            if (!string.Equals(extractedEncodedText, _expectedEncodedText, StringComparison.Ordinal))
            {
                MessageBox.Show(
                    "The text preparation and recovery metadata do not match. Please process the input again.",
                    "Text Preparation Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                btnConfirm.Enabled = false;
                return;
            }

            if (_expectedEncodedText.Length == 0)
            {
                MessageBox.Show(
                    "The message must contain at least one English letter or digit to enter the Enochian encryption process.",
                    "No Encodable Characters",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                btnConfirm.Enabled = false;
                return;
            }

            // Remember exactly which input produced this preview. If the user edits
            // the input afterward, confirmation will require processing it again.
            _processedRawInput = rawInput;

            // Show Result
            txtPreview.Text = processed;

            // Unlock Next Step
            btnConfirm.Enabled = true;

            sw.Stop();
            probe.StopAndAccumulate(); // <--- ADD TO TOTAL
            GlobalSession.LogEncTime("Step 3: Plaintext Prep", sw.Elapsed.TotalMilliseconds);
        }

        private void btnConfirm_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtPreview.Text))
            {
                MessageBox.Show("Preview is empty. Please click 'Process' first.");
                return;
            }

            

            // Do not bind old recovery metadata to a newly edited input string.
            string currentInput = radManual.Checked ? txtManualInput.Text : _fileContent;
            if (!string.Equals(currentInput, _processedRawInput, StringComparison.Ordinal))
            {
                MessageBox.Show(
                    "The input changed after processing. Click Process again before confirming.",
                    "Input Changed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                btnConfirm.Enabled = false;
                return;
            }

            // Save to Global Session
            GlobalSession.RawInput = currentInput;
            GlobalSession.PreProcessedText = txtPreview.Text;
            GlobalSession.RecoveryEvents = new List<PlaintextRecoveryEvent>(_pendingRecoveryEvents);
            GlobalSession.LowercaseLetterPositions = new List<int>(_pendingLowercaseLetterPositions);
            GlobalSession.ExpectedEncodedText = _expectedEncodedText;
            GlobalSession.EncodedCharacterCount = _expectedEncodedText.Length;

            GlobalSession.Step3_Done = true;
            MessageBox.Show("Plaintext Saved! Proceed to Step 4.");
            this.Close();
        }

        // --- REAL DOCX READER (No External Libraries Needed) ---
        private string ReadDocxFile(string filename)
        {
            try
            {
                using (ZipArchive zip = ZipFile.OpenRead(filename))
                {
                    var entry = zip.GetEntry("word/document.xml");
                    if (entry == null) return "";

                    using (Stream stream = entry.Open())
                    using (StreamReader reader = new StreamReader(stream))
                    {
                        string xml = reader.ReadToEnd();
                        XmlDocument doc = new XmlDocument();
                        doc.LoadXml(xml);

                        XmlNodeList textNodes = doc.GetElementsByTagName("w:t");
                        StringBuilder sb = new StringBuilder();
                        foreach (XmlNode node in textNodes) sb.Append(node.InnerText + " ");
                        return sb.ToString().Trim();
                    }
                }
            }
            catch { return ""; }
        }
    }
}
