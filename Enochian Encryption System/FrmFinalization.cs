using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    public partial class FrmFinalization : Form
    {
        public FrmFinalization()
        {
            InitializeComponent();
        }

        private void FrmFinalization_Load(object sender, EventArgs e)
        {
            if (!GlobalSession.DecStep7_Done)
            {
                // Optional warning
                // MessageBox.Show("Please complete Step 7 (Reversed Shifts) first.");
            }

            lblStatus.Text = "Ready to finalize...";
            txtCleanedInput.Text = GlobalSession.DecryptedText;
        }

        private void btnFinalize_Click(object sender, EventArgs e)
        {
            GlobalSession.ResetDecryptionMetrics();
            MetricProbe probe = new MetricProbe(false);
            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                string decryptedText = GlobalSession.DecryptedText;
                EnochianPayload payload = GlobalSession.FinalPayload;

                if (payload == null)
                    throw new InvalidOperationException("The authenticated package payload is not available.");
                if (string.IsNullOrEmpty(decryptedText))
                    throw new InvalidOperationException("No decrypted text was received from Step 7.");
                if (payload.EncodedCharacterCount <= 0 || decryptedText.Length != payload.EncodedCharacterCount)
                    throw new InvalidOperationException("The decrypted text length does not match the package metadata. Re-encrypt with the updated application.");
                if (payload.RecoveryEvents == null || payload.LowercaseLetterPositions == null)
                    throw new InvalidOperationException("Exact plaintext-recovery metadata is missing. Re-encrypt with the updated application.");

                // Rebuild original digits, decimal points, punctuation, whitespace,
                // line breaks, non-ASCII symbols, and original letter case.
                string restoredText = PlaintextRecovery.Restore(
                    decryptedText,
                    payload.RecoveryEvents,
                    payload.LowercaseLetterPositions);

                sw.Stop();
                probe.StopAndAccumulate();
                GlobalSession.LogDecTime("Step 8: Finalization", sw.Elapsed.TotalMilliseconds);

                txtFinalResult.Text = restoredText;
                lblStatus.Text = "Decryption Complete";
                lblStatus.ForeColor = Color.Green;
                btnSave.Enabled = true;
                GlobalSession.DecStep8_Done = true;

                MessageBox.Show(
                    "ORIGINAL MESSAGE RESTORED!\n\n" +
                    $"Recovered {restoredText.Length} original characters.\n" +
                    $"Final Length: {restoredText.Length}",
                    "Finalization Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                sw.Stop();
                lblStatus.Text = "Finalization Failed";
                lblStatus.ForeColor = Color.Red;
                MessageBox.Show("Finalization Error: " + ex.Message, "Exact Recovery Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Text File (*.txt)|*.txt";
                sfd.FileName = $"Decrypted_Message_{DateTime.Now:yyyyMMdd_HHmm}.txt";

                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    File.WriteAllText(sfd.FileName, txtFinalResult.Text);
                    MessageBox.Show("File Saved Successfully.");
                    GlobalSession.DecStep8_Done = true;
                    this.Close();
                }
            }
        }
    }
}