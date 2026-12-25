using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Enochian_Encryption_System
{
    public static class GlobalSession
    {
        #region 1. Session Configuration
        public static double Lx { get; set; }
        public static double Ly { get; set; }
        public static double Lz { get; set; }
        public static int C1 { get; set; }
        public static int C2 { get; set; }
        public static int[] SessionVector { get; set; }
        public static int EncryptedHeader { get; set; }
        #endregion

        #region 2. Keys
        // Receiver Keys
        public static int[] ReceiverPublicKey { get; set; }
        public static int[] ReceiverPrivateVector { get; set; }
        public static int ReceiverModulus { get; set; }
        public static int ReceiverMultiplier { get; set; }
        // SHA-256 fingerprint of the receiver public-key document. This is public metadata.
        public static string ReceiverKeyFingerprint { get; set; } = string.Empty;
        // RSA public key used only to wrap the random AES package key; private part stays with receiver.
        public static byte[] ReceiverPackageEncryptionPublicKey { get; set; } = Array.Empty<byte>();
        public static string ReceiverPackageKeyFingerprint { get; set; } = string.Empty;
        // Sender workflow readiness means PUBLIC key loaded; receiver private key is separate.
        public static bool ReceiverPrivateKeyLoaded { get; set; } = false;

        // Sender Keys
        public static int[] SenderPrivateVector { get; set; }
        public static int[] SenderPublicVector { get; set; }
        public static int SenderModulus { get; set; }
        public static int SenderMultiplier { get; set; }

        public static int SignatureTargetHash { get; set; }
        public static int[] FinalSignatureVector { get; set; }
        public static long HashModulus { get; set; }
        #endregion

        #region 3. Text Processing
        public static string RawInput { get; set; }
        public static string PreProcessedText { get; set; }
        public static string CleanedText { get; set; }
        public static List<CharMarker> RemovedSpecialChars { get; set; } = new List<CharMarker>();

        // Exact round-trip recovery metadata. ExpectedEncodedText is memory-only and is
        // deliberately NOT included in the transmitted payload.
        public static List<PlaintextRecoveryEvent> RecoveryEvents { get; set; } = new List<PlaintextRecoveryEvent>();
        public static List<int> LowercaseLetterPositions { get; set; } = new List<int>();
        public static string ExpectedEncodedText { get; set; } = string.Empty;
        public static int EncodedCharacterCount { get; set; }
        public static string FirstShiftOutput { get; set; }
        public static string EnochianMappedOutput { get; set; }
        public static string SecondShiftOutput { get; set; }
        #endregion

        #region 4. Encryption Core
        public static int MatrixSize { get; set; }
        public static List<int[,]> PlaintextMatrices { get; set; } = new List<int[,]>();
        public static List<string[,]> MarkerMatrices { get; set; } = new List<string[,]>();
        public static int LorentzInt1 { get; set; }
        public static int LorentzInt2 { get; set; }
        public static int LorentzInt3 { get; set; }
        public static int FinalLorentzInt { get; set; }
        public static int LorentzIterations { get; set; }
        public static double Sigma { get; set; }
        public static double Rho { get; set; }
        public static double Beta { get; set; }
        public static int IterationCount { get; set; }
        public static int[,] KeyMatrix { get; set; }
        public static double KeyFactor { get; set; }
        public static int[,] InverseKeyMatrix { get; set; }
        public static int KeyDeterminant { get; set; }
        public static List<int[,]> SBoxedMatrices { get; set; }

        public static List<int[,]> CipherMatrixList { get; set; }
        public static List<int[,]> EncryptedMatrices { get; set; }
        #endregion

        #region 5. Packaging
        public static List<string> CardTags { get; set; }
        public static List<int[,]> ShuffledDeck { get; set; }
        public static List<string> ShuffledTags { get; set; }
        public static int ShuffleSeed { get; set; }
        public static EnochianPayload FinalPayload { get; set; }
        public static string FinalPackageJson { get; set; }
        public static List<string> ReferenceHashList { get; set; } = new List<string>();
        #endregion

        #region 6. Decryption State
        public static int DecapsulatedID { get; set; }
        public static int HeaderID { get; set; }
        public static string DecryptedText { get; set; }
        #endregion

        #region 7. Timing Metrics
        public static Dictionary<string, double> EncryptionTimes { get; set; } = new Dictionary<string, double>();
        public static Dictionary<string, double> DecryptionTimes { get; set; } = new Dictionary<string, double>();

        public static void LogEncTime(string stepName, double ms)
        {
            if (EncryptionTimes.ContainsKey(stepName)) EncryptionTimes[stepName] = ms;
            else EncryptionTimes.Add(stepName, ms);
        }

        public static void LogDecTime(string stepName, double ms)
        {
            if (DecryptionTimes.ContainsKey(stepName)) DecryptionTimes[stepName] = ms;
            else DecryptionTimes.Add(stepName, ms);
        }

        public static double GetTotalEncryptionTime()
        {
            return EncryptionTimes.Sum(x => x.Value);
        }

        public static double GetTotalDecryptionTime()
        {
            return DecryptionTimes.Sum(x => x.Value);
        }
        #endregion

        #region 8. Progress Flags
        public static bool ReceiverKeyLoaded { get; set; } = false;

        public static bool Step1_Done { get; set; } = false;
        public static bool Step2_Done { get; set; } = false;
        public static bool Step3_Done { get; set; } = false;
        public static bool Step4_Done { get; set; } = false;
        public static bool Step5_Done { get; set; } = false;
        public static bool Step6_Done { get; set; } = false;
        public static bool Step7_Done { get; set; } = false;
        public static bool Step8_Done { get; set; } = false;
        public static bool Step9_Done { get; set; } = false;
        public static bool Step10_Done { get; set; } = false;
        public static bool Step11_Done { get; set; } = false;
        public static bool Step12_Done { get; set; } = false;
        public static bool Step13_Done { get; set; } = false;
        public static bool Step14_Done { get; set; } = false;
        public static bool Step15_Done { get; set; } = false;
        public static bool Step16_Done { get; set; } = false;

        public static bool DecStep1_Done { get; set; } = false;
        public static bool DecStep2_Done { get; set; } = false;
        public static bool DecStep3_Done { get; set; } = false;
        public static bool DecStep4_Done { get; set; } = false;
        public static bool DecStep5_Done { get; set; } = false;
        public static bool DecStep6_Done { get; set; } = false;
        public static bool DecStep7_Done { get; set; } = false;
        public static bool DecStep8_Done { get; set; } = false;
        #endregion

        #region 9. Benchmark Cache (FIXED: Using Dynamic)
        // [FIX] Using 'dynamic' prevents the accessibility error (CS0053)
        // This allows the code to work even if Benchmark.BenchResult is internal.
        public static dynamic SavedEncBenchmarks { get; set; } = null;
        public static dynamic SavedDecBenchmarks { get; set; } = null;
        #endregion

        // --- CUMULATIVE ENCRYPTION STATS ---
        public static double Total_Enc_TimeMs = 0;
        public static long Total_Enc_MemBytes = 0;
        public static double Total_Enc_CpuMs = 0;
        public static string Enc_Complexity = "O(N^3)";

        // 2. CORE ALGORITHM ONLY
        public static double Core_Enc_TimeMs = 0;
        public static double Core_Dec_TimeMs = 0;

        // --- CUMULATIVE DECRYPTION STATS ---
        public static double Total_Dec_TimeMs = 0;
        public static long Total_Dec_MemBytes = 0;
        public static double Total_Dec_CpuMs = 0;
        public static string Dec_Complexity = "O(N^3)";

        public static void ResetEncryptionMetrics()
        {
            Total_Enc_TimeMs = 0;
            Total_Enc_MemBytes = 0;
            Total_Enc_CpuMs = 0;
            SavedEncBenchmarks = null; // Reset cache
        }

        public static void ResetDecryptionMetrics()
        {
            Total_Dec_TimeMs = 0;
            Total_Dec_MemBytes = 0;
            Total_Dec_CpuMs = 0;
            SavedDecBenchmarks = null; // Reset cache
        }


        /// <summary>
        /// Starts a completely new sender-side operation.
        /// Receiver keys are deliberately preserved because they are configured
        /// independently and are not per-message session data.
        /// </summary>
        public static void BeginNewEncryptionWorkflow()
        {
            ClearTransientWorkflowData();

            Step1_Done = false;
            Step2_Done = false;
            Step3_Done = false;
            Step4_Done = false;
            Step5_Done = false;
            Step6_Done = false;
            Step7_Done = false;
            Step8_Done = false;
            Step9_Done = false;
            Step10_Done = false;
            Step11_Done = false;
            Step12_Done = false;
            Step13_Done = false;
            Step14_Done = false;
            Step15_Done = false;
            Step16_Done = false;

            DecStep1_Done = false;
            DecStep2_Done = false;
            DecStep3_Done = false;
            DecStep4_Done = false;
            DecStep5_Done = false;
            DecStep6_Done = false;
            DecStep7_Done = false;
            DecStep8_Done = false;

            EncryptionTimes.Clear();
            DecryptionTimes.Clear();
            ResetEncryptionMetrics();
            ResetDecryptionMetrics();
            Core_Enc_TimeMs = 0;
            Core_Dec_TimeMs = 0;

            // On the sender, readiness means a valid public-key document was loaded.
            // The receiver private vector is never required or loaded in this workflow.
            ReceiverPrivateVector = null;
            ReceiverPrivateKeyLoaded = false;
            ReceiverKeyLoaded = ReceiverPublicKey != null &&
                                ReceiverPublicKey.Length == 3 &&
                                ReceiverModulus > 1 &&
                                ReceiverMultiplier > 0 &&
                                !string.IsNullOrWhiteSpace(ReceiverKeyFingerprint) &&
                                ReceiverPackageEncryptionPublicKey != null &&
                                ReceiverPackageEncryptionPublicKey.Length > 0 &&
                                !string.IsNullOrWhiteSpace(ReceiverPackageKeyFingerprint);
        }

        /// <summary>
        /// Starts a new receiver-side operation. This is called when the
        /// Decryption workspace opens and again immediately before a newly
        /// authenticated package is copied into GlobalSession.
        /// </summary>
        public static void BeginNewDecryptionWorkflow()
        {
            ClearTransientWorkflowData();

            DecStep1_Done = false;
            DecStep2_Done = false;
            DecStep3_Done = false;
            DecStep4_Done = false;
            DecStep5_Done = false;
            DecStep6_Done = false;
            DecStep7_Done = false;
            DecStep8_Done = false;

            DecryptionTimes.Clear();
            ResetDecryptionMetrics();
            Core_Dec_TimeMs = 0;
            ReceiverPrivateVector = null;
            ReceiverPrivateKeyLoaded = false;
        }

        /// <summary>
        /// Clears message-specific values shared by the sender and receiver
        /// workflows. Long-lived receiver keys are intentionally not touched.
        /// </summary>
        private static void ClearTransientWorkflowData()
        {
            Lx = 0;
            Ly = 0;
            Lz = 0;
            C1 = 0;
            C2 = 0;
            SessionVector = null!;
            EncryptedHeader = 0;

            SenderPrivateVector = null!;
            SenderPublicVector = null!;
            SenderModulus = 0;
            SenderMultiplier = 0;
            SignatureTargetHash = 0;
            FinalSignatureVector = null!;
            HashModulus = 0;

            RawInput = string.Empty;
            PreProcessedText = string.Empty;
            CleanedText = string.Empty;
            RemovedSpecialChars = new List<CharMarker>();
            RecoveryEvents = new List<PlaintextRecoveryEvent>();
            LowercaseLetterPositions = new List<int>();
            ExpectedEncodedText = string.Empty;
            EncodedCharacterCount = 0;
            FirstShiftOutput = string.Empty;
            EnochianMappedOutput = string.Empty;
            SecondShiftOutput = string.Empty;

            MatrixSize = 0;
            PlaintextMatrices = new List<int[,]>();
            MarkerMatrices = new List<string[,]>();
            LorentzInt1 = 0;
            LorentzInt2 = 0;
            LorentzInt3 = 0;
            FinalLorentzInt = 0;
            LorentzIterations = 0;
            Sigma = 0;
            Rho = 0;
            Beta = 0;
            IterationCount = 0;
            KeyMatrix = null!;
            KeyFactor = 0;
            InverseKeyMatrix = null!;
            KeyDeterminant = 0;
            SBoxedMatrices = new List<int[,]>();
            CipherMatrixList = new List<int[,]>();
            EncryptedMatrices = new List<int[,]>();

            CardTags = new List<string>();
            ShuffledDeck = new List<int[,]>();
            ShuffledTags = new List<string>();
            ShuffleSeed = 0;
            FinalPayload = null!;
            FinalPackageJson = string.Empty;
            ReferenceHashList = new List<string>();

            DecapsulatedID = 0;
            HeaderID = 0;
            DecryptedText = string.Empty;
        }
    }

    #region Helper Classes
    [Serializable]
    public class CharMarker
    {
        public int Index { get; set; }
        public char Character { get; set; }
    }

    [Serializable]
    public class Card
    {
        public int Tag { get; set; }
        public int[,] Data { get; set; }
    }
    #endregion
}