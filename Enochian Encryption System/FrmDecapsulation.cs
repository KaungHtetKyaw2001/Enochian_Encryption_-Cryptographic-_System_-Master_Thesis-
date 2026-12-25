using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    public partial class FrmDecapsulation : Form
    {
        private int _receiverModulo;
        private int _receiverMultiplier;
        private int[] _receiverPrivateKey;

        public FrmDecapsulation()
        {
            InitializeComponent();
        }

        private void FrmDecapsulation_Load(object sender, EventArgs e)
        {
            if (!GlobalSession.DecStep2_Done)
            {
                MessageBox.Show("Sequence Error: Step 2 (Signature Verification) is not complete.", "Access Denied");
                Close();
                return;
            }

            EnochianPayload payload = GlobalSession.FinalPayload;
            if (payload == null)
            {
                MessageBox.Show("The authenticated package payload is missing. Load the package again.", "Package Error");
                Close();
                return;
            }

            if (!ReceiverKeyStore.TryLoad(
                out int[] localPrivateVector,
                out int[] localPublicVector,
                out int localModulus,
                out int localMultiplier,
                out string keyStoreError))
            {
                MessageBox.Show(keyStoreError, "Receiver Key Not Available", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
                return;
            }

            string localFingerprint = ReceiverPublicKeyFile.CreateFingerprint(
                localPublicVector, localModulus, localMultiplier);

            if (payload.ReceiverModulus != localModulus ||
                payload.ReceiverMultiplier != localMultiplier ||
                string.IsNullOrWhiteSpace(payload.ReceiverKeyFingerprint) ||
                !string.Equals(payload.ReceiverKeyFingerprint, localFingerprint, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                    "The locally stored receiver private key does not match the public-key fingerprint inside the authenticated package. Decapsulation was stopped.",
                    "Receiver Key Mismatch",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
                return;
            }

            _receiverModulo = localModulus;
            _receiverMultiplier = localMultiplier;
            _receiverPrivateKey = localPrivateVector;

            GlobalSession.ReceiverPrivateVector = (int[])localPrivateVector.Clone();
            GlobalSession.ReceiverPublicKey = localPublicVector;
            GlobalSession.ReceiverModulus = localModulus;
            GlobalSession.ReceiverMultiplier = localMultiplier;
            GlobalSession.ReceiverKeyFingerprint = localFingerprint;
            GlobalSession.ReceiverPrivateKeyLoaded = true;
            GlobalSession.ReceiverKeyLoaded = false;

            GlobalSession.LorentzInt1 = payload.LorentzInt1;
            GlobalSession.LorentzInt2 = payload.LorentzInt2;
            GlobalSession.LorentzInt3 = payload.LorentzInt3;
            GlobalSession.MatrixSize = payload.MatrixSize;
            GlobalSession.LorentzIterations = payload.IterationCount;
            GlobalSession.SenderPublicVector = payload.SenderPublicVector;
            GlobalSession.SenderModulus = payload.SenderModulus;
            GlobalSession.SenderMultiplier = payload.SenderMultiplier;

            if (payload.SessionVector == null || payload.SessionVector.Length != 3)
            {
                MessageBox.Show("The encrypted package does not contain a valid session vector.", "Package Error");
                Close();
                return;
            }

            txtEncHeader.Text = payload.TargetHashID.ToString();
            // Do not display the actual private values in the form.
            txtPrivKey.Text = "Protected local key loaded";
            txtModulo.Text = $"M = {_receiverModulo}";
            txtMultiplier.Text = _receiverMultiplier.ToString();
            // Display the reference vector from the authenticated, decrypted
            // payload. The receiver's private key remains hidden and local.
            lblOriginalSessionVector.Text = "[" + string.Join(", ", payload.SessionVector) + "]";
            lblStatus.Text = "Ready for Decapsulation...";
        }

        private void btnDecrypt_Click(object sender, EventArgs e)
        {
            GlobalSession.ResetDecryptionMetrics();
            MetricProbe probe = new MetricProbe(false);
            Stopwatch stopwatch = Stopwatch.StartNew();

            try
            {
                if (_receiverPrivateKey == null || _receiverPrivateKey.Length != 3)
                    throw new InvalidOperationException("The local receiver private key is unavailable.");
                if (_receiverModulo <= 0 || _receiverMultiplier <= 0)
                    throw new InvalidOperationException("The receiver key parameters are invalid.");

                int inverseMultiplier = ModInverse(_receiverMultiplier, _receiverModulo);
                if (inverseMultiplier < 0)
                    throw new InvalidOperationException("The receiver multiplier has no modular inverse. Regenerate the receiver key.");

                lblInverse.Text = $"Inverse (n^-1): {inverseMultiplier}";
                lblCalcs.Text = $"Calculating: Inv({_receiverMultiplier}, {_receiverModulo}) = {inverseMultiplier}";
                Application.DoEvents();

                if (!int.TryParse(txtEncHeader.Text, out int encryptedValue) || encryptedValue < 0)
                    throw new InvalidOperationException("The encrypted header value is invalid.");

                long calculation = (long)encryptedValue * inverseMultiplier;
                int decryptedScalar = (int)(calculation % _receiverModulo);
                lblFormula.Text = $"({encryptedValue} * {inverseMultiplier}) % {_receiverModulo} = {decryptedScalar}";

                if (!TryRecoverUniqueVector(decryptedScalar, _receiverPrivateKey, out int[] recoveredVector))
                    throw new InvalidOperationException(
                        "The header did not map to exactly one session vector. The receiver key or package is inconsistent.");

                string recoveredVectorText = "[" + string.Join(", ", recoveredVector) + "]";
                lblResultVector.Text = recoveredVectorText;

                int[]? expectedVector = GlobalSession.FinalPayload?.SessionVector;
                bool isMatch = VectorsEqual(recoveredVector, expectedVector);

                if (!isMatch)
                {
                    lblComparison.Text = "INVALID: MISMATCH";
                    lblComparison.ForeColor = Color.Red;
                    lblStatus.Text = "FAILED";
                    lblStatus.BackColor = Color.Red;
                    throw new InvalidOperationException(
                        "The recovered vector does not match the authenticated session vector inside the package.");
                }

                lblComparison.Text = "VALID: MATCH FOUND";
                lblComparison.ForeColor = Color.Green;
                lblStatus.Text = "SESSION RESTORED";
                lblStatus.BackColor = Color.LightGreen;

                GlobalSession.SessionVector = (int[])recoveredVector.Clone();
                GlobalSession.DecapsulatedID = decryptedScalar;
                GlobalSession.DecStep3_Done = true;

                stopwatch.Stop();
                probe.StopAndAccumulate();
                GlobalSession.LogDecTime("Step 3: Decapsulation", stopwatch.Elapsed.TotalMilliseconds);

                MessageBox.Show(
                    "Decapsulation successful.\n\n" +
                    "The session vector was recovered using the receiver's locally protected private key and verified against the authenticated package metadata.",
                    "Decapsulation Complete",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                btnConfirm.Enabled = true;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                lblStatus.Text = "FAILED";
                lblStatus.BackColor = Color.Red;
                MessageBox.Show("Decapsulation Error: " + ex.Message, "Decapsulation Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static bool TryRecoverUniqueVector(int target, int[] privateKey, out int[] vector)
        {
            vector = Array.Empty<int>();
            if (privateKey == null || privateKey.Length != 3 || !ReceiverKeyStore.HasUniqueSubsetSums(privateKey))
                return false;

            int[] match = null;
            int matchCount = 0;

            for (int mask = 0; mask < 8; mask++)
            {
                int sum = 0;
                int[] candidate = new int[3];
                for (int bit = 0; bit < 3; bit++)
                {
                    candidate[bit] = (mask & (1 << bit)) != 0 ? 1 : 0;
                    if (candidate[bit] == 1)
                        sum += privateKey[bit];
                }

                if (sum == target)
                {
                    matchCount++;
                    match = candidate;
                }
            }

            if (matchCount != 1 || match == null)
                return false;

            vector = match;
            return true;
        }

        private static bool VectorsEqual(int[]? first, int[]? second)
        {
            if (first == null || second == null || first.Length != second.Length)
                return false;
            for (int i = 0; i < first.Length; i++)
            {
                if (first[i] != second[i])
                    return false;
            }
            return true;
        }

        private static int ModInverse(int a, int modulus)
        {
            if (modulus <= 1)
                return -1;

            long t = 0;
            long newT = 1;
            long r = modulus;
            long newR = a % modulus;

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

        private void btnConfirm_Click(object sender, EventArgs e)
        {
            Close();
        }
    }
}
