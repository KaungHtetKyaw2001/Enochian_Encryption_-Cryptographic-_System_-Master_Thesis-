
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Enochian_Encryption_System
{
    /// <summary>
    /// Password dialog created programmatically.
    /// Does not require or modify any Windows Forms Designer files.
    /// </summary>
    internal static class PasswordPrompt
    {
        public static bool TryRequestPassword(
            IWin32Window? owner,
            string title,
            string message,
            bool confirmPassword,
            out string password)
        {
            password = string.Empty;

            // Use a local variable because an out parameter
            // cannot be captured inside a lambda expression.
            string acceptedPassword = string.Empty;

            using Form dialog = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                AutoScaleMode = AutoScaleMode.Font,
                ClientSize = new Size(470, confirmPassword ? 220 : 175),
                Font = SystemFonts.MessageBoxFont
            };

            Label messageLabel = new Label
            {
                Text = message,
                AutoSize = false,
                Location = new Point(16, 14),
                Size = new Size(438, 38)
            };

            Label passwordLabel = new Label
            {
                Text = "Passphrase:",
                AutoSize = true,
                Location = new Point(16, 62)
            };

            TextBox passwordBox = new TextBox
            {
                Location = new Point(16, 84),
                Size = new Size(438, 25),
                UseSystemPasswordChar = true,
                MaxLength = 1024
            };

            TextBox? confirmationBox = null;

            if (confirmPassword)
            {
                Label confirmationLabel = new Label
                {
                    Text = "Confirm passphrase:",
                    AutoSize = true,
                    Location = new Point(16, 119)
                };

                confirmationBox = new TextBox
                {
                    Location = new Point(16, 141),
                    Size = new Size(438, 25),
                    UseSystemPasswordChar = true,
                    MaxLength = 1024
                };

                dialog.Controls.Add(confirmationLabel);
                dialog.Controls.Add(confirmationBox);
            }

            Button okButton = new Button
            {
                Text = "Continue",
                Size = new Size(100, 30),
                Location = new Point(246, confirmPassword ? 181 : 133),
                DialogResult = DialogResult.None
            };

            Button cancelButton = new Button
            {
                Text = "Cancel",
                Size = new Size(100, 30),
                Location = new Point(354, confirmPassword ? 181 : 133),
                DialogResult = DialogResult.Cancel
            };

            okButton.Click += (_, _) =>
            {
                string entered = passwordBox.Text;

                if (entered.Length < 12)
                {
                    MessageBox.Show(
                        dialog,
                        "Use a passphrase with at least 12 characters. A longer unique passphrase is recommended.",
                        "Passphrase Too Short",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);

                    passwordBox.Focus();
                    return;
                }

                if (confirmPassword &&
                    !string.Equals(
                        entered,
                        confirmationBox?.Text,
                        StringComparison.Ordinal))
                {
                    MessageBox.Show(
                        dialog,
                        "The passphrases do not match. Please try again.",
                        "Passphrase Mismatch",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);

                    confirmationBox?.Clear();
                    confirmationBox?.Focus();
                    return;
                }

                // Store the value in a local variable.
                // Do not access the out parameter inside this lambda.
                acceptedPassword = entered;

                dialog.DialogResult = DialogResult.OK;
                dialog.Close();
            };

            dialog.Controls.Add(messageLabel);
            dialog.Controls.Add(passwordLabel);
            dialog.Controls.Add(passwordBox);
            dialog.Controls.Add(okButton);
            dialog.Controls.Add(cancelButton);

            dialog.AcceptButton = okButton;
            dialog.CancelButton = cancelButton;

            DialogResult result = owner == null
                ? dialog.ShowDialog()
                : dialog.ShowDialog(owner);

            // Assign the out parameter after the lambda has finished.
            if (result != DialogResult.OK)
            {
                return false;
            }

            password = acceptedPassword;
            return true;
        }
    }
}
