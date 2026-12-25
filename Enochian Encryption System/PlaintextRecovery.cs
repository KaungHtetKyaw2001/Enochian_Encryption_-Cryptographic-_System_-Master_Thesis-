using System;
using System.Collections.Generic;
using System.Text;

namespace Enochian_Encryption_System
{
    /// <summary>
    /// Builds compact formatting/substitution metadata without storing the original
    /// plaintext. The metadata is serialized only inside the authenticated package.
    /// </summary>
    internal static class PlaintextRecovery
    {
        private static readonly string[] DigitWords =
        {
            "ZERO", "ONE", "TWO", "THREE", "FOUR",
            "FIVE", "SIX", "SEVEN", "EIGHT", "NINE"
        };

        public static void BuildMetadata(
            string originalText,
            out List<PlaintextRecoveryEvent> recoveryEvents,
            out List<int> lowercaseLetterPositions,
            out string expectedEncodedText)
        {
            if (originalText == null)
                throw new ArgumentNullException(nameof(originalText));

            recoveryEvents = new List<PlaintextRecoveryEvent>();
            lowercaseLetterPositions = new List<int>();
            StringBuilder encoded = new StringBuilder();

            foreach (char ch in originalText)
            {
                if (IsAsciiLetter(ch))
                {
                    int encodedIndex = encoded.Length;
                    encoded.Append(char.ToUpperInvariant(ch));

                    if (char.IsLower(ch))
                        lowercaseLetterPositions.Add(encodedIndex);
                }
                else if (ch >= '0' && ch <= '9')
                {
                    string word = DigitWords[ch - '0'];
                    recoveryEvents.Add(new PlaintextRecoveryEvent
                    {
                        OutputStartIndex = encoded.Length,
                        OutputLength = word.Length,
                        OriginalCodeUnit = ch
                    });
                    encoded.Append(word);
                }
                else if (ch == '.')
                {
                    const string word = "POINT";
                    recoveryEvents.Add(new PlaintextRecoveryEvent
                    {
                        OutputStartIndex = encoded.Length,
                        OutputLength = word.Length,
                        OriginalCodeUnit = ch
                    });
                    encoded.Append(word);
                }
                else
                {
                    // Spaces, punctuation, line breaks, and non-ASCII characters are
                    // restored at this location; they do not enter the Enochian path.
                    recoveryEvents.Add(new PlaintextRecoveryEvent
                    {
                        OutputStartIndex = encoded.Length,
                        OutputLength = 0,
                        OriginalCodeUnit = ch
                    });
                }
            }

            expectedEncodedText = encoded.ToString();
        }

        /// <summary>
        /// Extracts the exact A-Z stream that Step 4 should pass into the cipher.
        /// It matches the text-cleaning stage after NumberConverter has expanded digits.
        /// </summary>
        public static string ExtractAsciiLetters(string text)
        {
            if (text == null)
                throw new ArgumentNullException(nameof(text));

            StringBuilder result = new StringBuilder(text.Length);
            foreach (char ch in text)
            {
                if (IsAsciiLetter(ch))
                    result.Append(char.ToUpperInvariant(ch));
            }
            return result.ToString();
        }

        /// <summary>
        /// Reconstructs original case, digits, decimal points, whitespace, and
        /// punctuation from the decrypted A-Z stream and authenticated metadata.
        /// </summary>
        public static string Restore(
            string decryptedEncodedText,
            IList<PlaintextRecoveryEvent> recoveryEvents,
            IList<int> lowercaseLetterPositions)
        {
            if (decryptedEncodedText == null)
                throw new ArgumentNullException(nameof(decryptedEncodedText));
            if (recoveryEvents == null)
                throw new ArgumentNullException(nameof(recoveryEvents));
            if (lowercaseLetterPositions == null)
                throw new ArgumentNullException(nameof(lowercaseLetterPositions));

            HashSet<int> lowercase = new HashSet<int>();
            foreach (int position in lowercaseLetterPositions)
            {
                if (position < 0 || position >= decryptedEncodedText.Length)
                    throw new InvalidOperationException("The lowercase recovery metadata contains an invalid position.");
                lowercase.Add(position);
            }

            StringBuilder restored = new StringBuilder();
            int cursor = 0;

            foreach (PlaintextRecoveryEvent item in recoveryEvents)
            {
                if (item == null)
                    throw new InvalidOperationException("The package contains an empty recovery metadata item.");
                if (item.OutputStartIndex < cursor || item.OutputStartIndex > decryptedEncodedText.Length)
                    throw new InvalidOperationException("The package recovery metadata is out of order or outside the decrypted text.");
                if (item.OutputLength < 0 || item.OriginalCodeUnit < char.MinValue || item.OriginalCodeUnit > char.MaxValue)
                    throw new InvalidOperationException("The package contains invalid recovery metadata.");

                AppendRestoredRange(decryptedEncodedText, cursor, item.OutputStartIndex, lowercase, restored);
                cursor = item.OutputStartIndex;

                if (item.OutputLength > 0)
                {
                    if (item.OutputStartIndex + item.OutputLength > decryptedEncodedText.Length)
                        throw new InvalidOperationException("A numeric substitution exceeds the decrypted text length.");

                    char originalCharacter = (char)item.OriginalCodeUnit;
                    string expectedToken;
                    if (originalCharacter >= '0' && originalCharacter <= '9')
                        expectedToken = DigitWords[originalCharacter - '0'];
                    else if (originalCharacter == '.')
                        expectedToken = "POINT";
                    else
                        throw new InvalidOperationException("The package contains an unsupported expanded-character mapping.");

                    if (expectedToken.Length != item.OutputLength)
                        throw new InvalidOperationException("The package contains an inconsistent numeric substitution length.");

                    restored.Append(originalCharacter);
                    cursor += item.OutputLength;
                }
                else
                {
                    restored.Append((char)item.OriginalCodeUnit);
                }
            }

            AppendRestoredRange(decryptedEncodedText, cursor, decryptedEncodedText.Length, lowercase, restored);
            return restored.ToString();
        }

        private static void AppendRestoredRange(
            string source,
            int start,
            int end,
            HashSet<int> lowercasePositions,
            StringBuilder destination)
        {
            for (int i = start; i < end; i++)
            {
                char ch = source[i];
                destination.Append(lowercasePositions.Contains(i) ? char.ToLowerInvariant(ch) : ch);
            }
        }

        private static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }
    }
}
