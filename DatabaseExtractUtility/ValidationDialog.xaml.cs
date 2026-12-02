using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DatabaseExtractUtility
{
    public partial class ValidationDialog : Window
    {
        public bool Result { get; private set; } = false;

        public enum DialogMode { Ok, YesNo }

        private ValidationDialog(string title, string message, DialogMode mode,
                                  string accentHex, string iconGlyph, string codeSnippet = null)
        {
            InitializeComponent();

            foreach (var dict in Application.Current.Resources.MergedDictionaries)
                Resources.MergedDictionaries.Add(dict);

            TitleText.Text   = title;
            MessageText.Text = message;

            var accent = (SolidColorBrush)new BrushConverter().ConvertFrom(accentHex);
            AccentBar.Background = accent;
            IconText.Text        = iconGlyph;
            IconText.Foreground  = accent;

            if (!string.IsNullOrEmpty(codeSnippet))
            {
                CodeText.Text        = codeSnippet;
                CodeBlock.Visibility = Visibility.Visible;
            }

            if (mode == DialogMode.Ok)
            {
                BtnOk.Visibility  = Visibility.Visible;
                BtnYes.Visibility = Visibility.Collapsed;
                BtnNo.Visibility  = Visibility.Collapsed;
            }
            else
            {
                BtnOk.Visibility  = Visibility.Collapsed;
                BtnYes.Visibility = Visibility.Visible;
                BtnNo.Visibility  = Visibility.Visible;
            }
        }

        // --- Static helpers ---

        public static void ShowWarning(Window owner, string title, string message, string codeSnippet = null)
        {
            var dlg = new ValidationDialog(title, message, DialogMode.Ok, "#E8A838", "⚠", codeSnippet) { Owner = owner };
            dlg.ShowDialog();
        }

        public static void ShowError(Window owner, string title, string message, string codeSnippet = null)
        {
            var dlg = new ValidationDialog(title, message, DialogMode.Ok, "#E05252", "✕", codeSnippet) { Owner = owner };
            dlg.ShowDialog();
        }

        public static bool ShowConfirm(Window owner, string title, string message, string codeSnippet = null)
        {
            var dlg = new ValidationDialog(title, message, DialogMode.YesNo, "#E8A838", "⚠", codeSnippet) { Owner = owner };
            dlg.ShowDialog();
            return dlg.Result;
        }

        // --- Keyboard shortcuts ---

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Result = false;
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                // OK mode → confirm; YesNo mode → Yes
                if (BtnOk.Visibility == Visibility.Visible)
                {
                    Result = false;
                    Close();
                }
                else
                {
                    Result = true;
                    Close();
                }
                e.Handled = true;
            }
        }

        // --- Button handlers ---

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Result = false;
            Close();
        }

        private void BtnYes_Click(object sender, RoutedEventArgs e)
        {
            Result = true;
            Close();
        }

        private void BtnNo_Click(object sender, RoutedEventArgs e)
        {
            Result = false;
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Result = false;
            Close();
        }
    }
}
