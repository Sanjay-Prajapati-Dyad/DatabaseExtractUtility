using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Small always-on-top credential helper that pops up alongside the browser login page.
    /// Built entirely in code — no XAML file needed.
    /// </summary>
    internal sealed class LoginHelperWindow : Window
    {
        private readonly string _username;
        private readonly string _password;
        private TextBlock _feedbackBlock;
        private DispatcherTimer _feedbackTimer;

        internal LoginHelperWindow(string instanceName, string username, string password)
        {
            _username = username;
            _password = password;

            Title = "Login Helper";
            Width = 340;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(30, 30, 46));
            FontFamily = new FontFamily("Segoe UI");

            var root = new StackPanel { Margin = new Thickness(16) };

            // Header
            root.Children.Add(new TextBlock
            {
                Text = "🔐  Login Credentials",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 4)
            });
            root.Children.Add(new TextBlock
            {
                Text = instanceName,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(0, 0, 0, 14)
            });

            // Username row
            if (!string.IsNullOrWhiteSpace(username))
                root.Children.Add(BuildRow("Username", username, false));

            // Password row
            if (!string.IsNullOrWhiteSpace(password))
                root.Children.Add(BuildRow("Password", password, true));

            // Feedback line
            _feedbackBlock = new TextBlock
            {
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(74, 222, 128)),
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            root.Children.Add(_feedbackBlock);

            // Close button
            var closeBtn = new Button
            {
                Content = "Close",
                Height = 28,
                Margin = new Thickness(0, 14, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            closeBtn.Click += (s, e) => Close();
            root.Children.Add(closeBtn);

            Content = root;
        }

        private StackPanel BuildRow(string label, string value, bool isPassword)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                Margin = new Thickness(0, 0, 0, 4)
            });

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (isPassword)
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Value display (PasswordBox-style masking for password)
            FrameworkElement valueDisplay;
            if (isPassword)
            {
                var pb = new PasswordBox
                {
                    IsEnabled = false,
                    Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 4, 8, 4),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                pb.Password = value;
                valueDisplay = pb;
            }
            else
            {
                valueDisplay = new TextBox
                {
                    Text = value,
                    IsReadOnly = true,
                    Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(8, 4, 8, 4),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
            }
            Grid.SetColumn(valueDisplay, 0);
            row.Children.Add(valueDisplay);

            // Show/hide toggle for password
            if (isPassword)
            {
                var showBtn = new Button
                {
                    Content = "👁",
                    Width = 32,
                    Height = 28,
                    Margin = new Thickness(4, 0, 0, 0),
                    Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "Show / Hide"
                };
                bool visible = false;
                showBtn.Click += (s, e) =>
                {
                    visible = !visible;
                    if (visible)
                    {
                        // Replace PasswordBox with TextBox showing plain text
                        var tb = new TextBox
                        {
                            Text = value,
                            IsReadOnly = true,
                            Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                            Foreground = Brushes.White,
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(8, 4, 8, 4),
                            VerticalContentAlignment = VerticalAlignment.Center
                        };
                        Grid.SetColumn(tb, 0);
                        row.Children.Remove(valueDisplay);
                        row.Children.Insert(0, tb);
                    }
                    else
                    {
                        var pb2 = new PasswordBox
                        {
                            IsEnabled = false,
                            Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                            Foreground = Brushes.White,
                            BorderThickness = new Thickness(0),
                            Padding = new Thickness(8, 4, 8, 4),
                            VerticalContentAlignment = VerticalAlignment.Center
                        };
                        pb2.Password = value;
                        Grid.SetColumn(pb2, 0);
                        row.Children.RemoveAt(0);
                        row.Children.Insert(0, pb2);
                    }
                };
                Grid.SetColumn(showBtn, 1);
                row.Children.Add(showBtn);
            }

            // Copy button
            var copyBtn = new Button
            {
                Content = "📋",
                Width = 32,
                Height = 28,
                Margin = new Thickness(4, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"Copy {label}"
            };
            copyBtn.Click += (s, e) =>
            {
                Clipboard.SetText(value);
                ShowFeedback($"✅  {label} copied to clipboard");
            };
            Grid.SetColumn(copyBtn, isPassword ? 2 : 1);
            row.Children.Add(copyBtn);

            panel.Children.Add(row);
            return panel;
        }

        private void ShowFeedback(string message)
        {
            _feedbackBlock.Text = message;
            _feedbackBlock.Visibility = Visibility.Visible;

            _feedbackTimer?.Stop();
            _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _feedbackTimer.Tick += (s, e) =>
            {
                _feedbackBlock.Visibility = Visibility.Collapsed;
                _feedbackTimer.Stop();
            };
            _feedbackTimer.Start();
        }
    }
}
