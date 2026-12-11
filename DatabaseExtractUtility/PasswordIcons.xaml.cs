using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Show/Hide (hold) and Copy icons for a PasswordBox, identical to the ones in the
    /// DATABASE CONNECTION section. Point it at the PasswordBox and at the TextBox that
    /// is shown in its place while the password is revealed:
    /// <code>
    /// &lt;local:PasswordIcons PasswordBox="{Binding ElementName=pwd}" VisibleBox="{Binding ElementName=txtVisible}"/&gt;
    /// </code>
    /// </summary>
    public partial class PasswordIcons : UserControl
    {
        private const string OpenEyePathData   = "M1,12C1,12,5,4,12,4C19,4,23,12,23,12C23,12,19,20,12,20C5,20,1,12,1,12ZM12,16C14.2091,16,16,14.2091,16,12C16,9.7909,14.2091,8,12,8C9.7909,8,8,9.7909,8,12C8,14.2091,9.7909,16,12,16ZM12,14C10.8954,14,10,13.1046,10,12C10,10.8954,10.8954,10,12,10C13.1046,10,14,10.8954,14,12C14,13.1046,13.1046,14,12,14Z";
        private const string ClosedEyePathData = "M1,12C1,12,5,4,12,4C19,4,23,12,23,12C23,12,19,20,12,20C5,20,1,12,1,12Z M12,16C14.21,16,16,14.21,16,12C16,9.79,14.21,8,12,8C9.79,8,8,9.79,8,12C8,14.21,9.79,16,12,16Z M2,2L22,22";
        private const string CopyPathData      = "M16,1H4C2.9,1 2,1.9 2,3V17H4V3H16V1ZM19,5H8C6.9,5 6,5.9 6,7V21C6,22.1 6.9,23 8,23H19C20.1,23 21,22.1 21,21V7C21,5.9 20.1,5 19,5ZM19,21H8V7H19V21Z";
        private const string CopiedPathData    = "M14 8h16V4H6v32h8zM42 44H18V12h24v32z";

        public static readonly DependencyProperty PasswordBoxProperty =
            DependencyProperty.Register(nameof(PasswordBox), typeof(PasswordBox), typeof(PasswordIcons));

        public static readonly DependencyProperty VisibleBoxProperty =
            DependencyProperty.Register(nameof(VisibleBox), typeof(TextBox), typeof(PasswordIcons));

        /// <summary>The masked password field.</summary>
        public PasswordBox PasswordBox
        {
            get { return (PasswordBox)GetValue(PasswordBoxProperty); }
            set { SetValue(PasswordBoxProperty, value); }
        }

        /// <summary>The plain-text field shown in place of the PasswordBox while revealed.</summary>
        public TextBox VisibleBox
        {
            get { return (TextBox)GetValue(VisibleBoxProperty); }
            set { SetValue(VisibleBoxProperty, value); }
        }

        private bool _revealed;
        private Visibility _pwdVisibilityBefore = Visibility.Visible;
        private Visibility _txtVisibilityBefore = Visibility.Collapsed;

        public PasswordIcons()
        {
            InitializeComponent();
            SetEyeIcon(closed: true);
            SetCopyIcon(copy: true);
        }

        private void SetEyeIcon(bool closed)
        {
            EyeIconPath.Data = Geometry.Parse(closed ? ClosedEyePathData : OpenEyePathData);
        }

        private void SetCopyIcon(bool copy)
        {
            CopyIconPath.Data = Geometry.Parse(copy ? CopyPathData : CopiedPathData);
        }

        private void Eye_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var pwd = PasswordBox;
            var txt = VisibleBox;
            if (pwd == null || txt == null || _revealed) return;

            _revealed = true;
            _pwdVisibilityBefore = pwd.Visibility;
            _txtVisibilityBefore = txt.Visibility;

            txt.Text = pwd.Password;
            // SetCurrentValue keeps any existing bindings (e.g. rights-based visibility) intact
            txt.SetCurrentValue(VisibilityProperty, Visibility.Visible);
            pwd.SetCurrentValue(VisibilityProperty, Visibility.Collapsed);
            SetEyeIcon(closed: false);
        }

        private void Eye_MouseUp(object sender, MouseEventArgs e)
        {
            if (!_revealed) return;
            _revealed = false;

            var pwd = PasswordBox;
            var txt = VisibleBox;
            if (pwd != null) pwd.SetCurrentValue(VisibilityProperty, _pwdVisibilityBefore);
            if (txt != null)
            {
                txt.SetCurrentValue(VisibilityProperty, _txtVisibilityBefore);
                txt.Text = string.Empty; // do not leave the password lying in the plain-text box
            }
            SetEyeIcon(closed: true);
        }

        private void Copy_MouseDown(object sender, MouseButtonEventArgs e)
        {
            var pwd = PasswordBox;
            if (pwd == null) return;

            try
            {
                Clipboard.SetText(pwd.Password ?? string.Empty);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Clipboard briefly locked by another application; ignore like a missed click
            }
            SetCopyIcon(copy: false);
        }

        private void Copy_MouseUp(object sender, MouseEventArgs e)
        {
            SetCopyIcon(copy: true);
        }
    }
}
