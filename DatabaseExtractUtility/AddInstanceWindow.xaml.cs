using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using DatabaseExtractUtility.Services;

namespace DatabaseExtractUtility
{
    public partial class AddInstanceWindow : Window
    {
        // Patterns that match the standard release-email format:
        //   Database IP :- 43.205.179.138
        //   Database Name :- ALIS_PROD_Blue_4_1_23
        //   URL :- https://prod-alis-4-1-23.dyadtech.com/ALIS.BMS/APP/#/login
        //   Version Number :- 4.1.23.0
        private static readonly Regex _serverRe  = new Regex(@"Database\s+IP\s*:-?\s*([\d.]+)",             RegexOptions.IgnoreCase);
        private static readonly Regex _dbRe       = new Regex(@"Database\s+Name\s*:-?\s*(\S+)",              RegexOptions.IgnoreCase);
        private static readonly Regex _urlRe      = new Regex(@"URL\s*:-?\s*(https?://[^\s/]+)",             RegexOptions.IgnoreCase);
        private static readonly Regex _versionRe  = new Regex(@"Version\s+Number\s*:-?\s*([\d.]+)",          RegexOptions.IgnoreCase);

        private bool _editMode;
        private string _originalStrUrl;
        private string _originalId;

        public AddInstanceWindow()
        {
            InitializeComponent();
            PopulateCopyFromComboBox();
        }

        public AddInstanceWindow(string defaultUserId, string defaultPassword)
        {
            InitializeComponent();
            PopulateCopyFromComboBox();
            txtUserId.Text = defaultUserId;
            pwdPassword.Password = defaultPassword;
            txtPassword.Text     = defaultPassword;
        }

        // Parallel list: index 0 = null (placeholder), indices 1+ map to instances
        private List<Instance> _copyInstances = new List<Instance>();

        private void PopulateCopyFromComboBox()
        {
            _copyInstances.Clear();
            cboCopyFromInstance.Items.Clear();

            _copyInstances.Add(null); // index 0 = placeholder
            cboCopyFromInstance.Items.Add("— Select an instance —");

            var instances = InstanceDataService.Instance.GetInstances()
                .OrderBy(i => i.alisVersion.ToString())
                .ThenBy(i => i.strFullName)
                .ToList();

            foreach (var inst in instances)
            {
                _copyInstances.Add(inst);
                cboCopyFromInstance.Items.Add(inst.FullNameWithInstanceType);
            }

            cboCopyFromInstance.SelectedIndex = 0;
        }

        private Instance GetSelectedCopyInstance()
        {
            int idx = cboCopyFromInstance.SelectedIndex;
            if (idx <= 0 || _copyInstances == null || idx >= _copyInstances.Count) return null;
            return _copyInstances[idx];
        }

        public AddInstanceWindow(Instance instanceToEdit)
        {
            InitializeComponent();

            _editMode = true;
            _originalStrUrl = instanceToEdit.strURL ?? "";
            _originalId = instanceToEdit.Id;

            // Switch window chrome
            Title = "Edit Instance";
            windowRoot.Title = "Edit Instance";
            btnSaveInstance.Content = "💾  SAVE CHANGES";

            // Hide email-parse section — not needed when editing
            borderEmailSection.Visibility = Visibility.Collapsed;
            txtDividerLabel.Visibility = Visibility.Collapsed;

            // Pre-populate fields
            txtStrName.Text     = instanceToEdit.strName ?? "";
            txtStrFullName.Text = instanceToEdit.strFullName ?? "";
            txtServer.Text      = instanceToEdit.strServer ?? "";
            txtDatabase.Text    = instanceToEdit.strDatabase ?? "";
            txtUserId.Text      = instanceToEdit.strUserId ?? "";
            pwdPassword.Password = instanceToEdit.strPassword ?? "";
            txtPassword.Text     = instanceToEdit.strPassword ?? "";
            txtUrl.Text         = instanceToEdit.strURL ?? "";
            txtBuildVersion.Text = instanceToEdit.strBuildVersion ?? "";
            txtImName.Text      = instanceToEdit.strIMName ?? "";
            string cred = instanceToEdit.strCredentials ?? "";
            int credSlash = cred.IndexOf('/');
            txtCredentialUser.Text          = credSlash >= 0 ? cred.Substring(0, credSlash) : cred;
            string credPwd                  = credSlash >= 0 ? cred.Substring(credSlash + 1) : "";
            pwdCredentialPassword.Password  = credPwd;
            txtCredentialPassword.Text      = credPwd;

            txtBuildReleaseDate.Text = instanceToEdit.strBuildReleaseDate ?? "";

            chkActive.IsChecked      = instanceToEdit.flg_active;
            chkVpnRequired.IsChecked = instanceToEdit.VpnRequired;

            // ALIS version
            switch (instanceToEdit.alisVersion)
            {
                case ALISVersion.Sapphire: cboAlisVersion.SelectedIndex = 1; break;
                case ALISVersion.DX:       cboAlisVersion.SelectedIndex = 2; break;
                default:                   cboAlisVersion.SelectedIndex = 0; break; // Emerald
            }

            // Instance type — order: PROD(0), LIVE(1), PRE-PROD(2), UAT(3), DEV(4)
            string it = instanceToEdit.InstanceType ?? "";
            if      (it.Equals("LIVE",    StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 1;
            else if (it.Equals("PRE-PROD",StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 2;
            else if (it.Equals("UAT",     StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 3;
            else if (it.Equals("DEV",     StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 4;
            else                                                                cboInstanceType.SelectedIndex = 0; // PROD
        }

        private void ShowCopyWarning()
        {
            bdCopyWarning.Visibility = Visibility.Visible;
            tbCopyWarningText.BeginAnimation(System.Windows.Controls.TextBlock.ForegroundProperty, null);
            tbCopyWarningText.Foreground = System.Windows.Media.Brushes.White;
        }

        private void HideCopyWarning()
        {
            if (bdCopyWarning != null) bdCopyWarning.Visibility = Visibility.Collapsed;
        }

        private void CboCopyFromInstance_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            HideCopyWarning();
            if (cboCopyFromInstance.SelectedIndex <= 0)
                ResetCopyFields();
        }

        private void CboCopyFromInstance_DropDownClosed(object sender, EventArgs e)
        {
            HideCopyWarning();
            if (cboCopyFromInstance.SelectedIndex <= 0)
                ResetCopyFields();
        }

        private void ResetCopyFields()
        {
            txtDividerLabel.Visibility = Visibility.Collapsed;
            txtStrName.Text     = "";
            txtStrFullName.Text = "";
            txtServer.Text      = "";
            txtDatabase.Text    = "";
            txtUserId.Text      = "ieng_dev";
            pwdPassword.Password  = "";
            txtPassword.Text      = "";
            txtUrl.Text         = "";
            txtBuildVersion.Text  = "";
            txtBuildReleaseDate.Text = "";
            txtImName.Text      = "N/A";
            txtCredentialUser.Text         = "";
            pwdCredentialPassword.Password = "";
            txtCredentialPassword.Text     = "";
            chkVpnRequired.IsChecked = false;
            chkActive.IsChecked      = true;
            cboAlisVersion.SelectedIndex   = 2; // DX (window default)
            cboInstanceType.SelectedIndex  = 0; // PROD
        }

        private void BtnCopyFromInstance_Click(object sender, RoutedEventArgs e)
        {
            var src = GetSelectedCopyInstance();
            if (src == null)
            {
                ShowCopyWarning();
                return;
            }
            HideCopyWarning();

            // Copy all connection/config fields
            txtServer.Text        = src.strServer ?? "";
            txtDatabase.Text      = src.strDatabase ?? "";
            txtUserId.Text        = src.strUserId ?? "";
            pwdPassword.Password  = src.strPassword ?? "";
            txtPassword.Text      = src.strPassword ?? "";
            txtUrl.Text           = src.strURL ?? "";
            txtBuildVersion.Text  = src.strBuildVersion ?? "";
            txtBuildReleaseDate.Text = src.strBuildReleaseDate ?? "";
            txtImName.Text        = src.strIMName ?? "";
            chkVpnRequired.IsChecked = src.VpnRequired;
            chkActive.IsChecked      = src.flg_active;

            // Credentials
            string credUser = src.CredentialUser;
            string credPwd  = src.CredentialPassword;
            txtCredentialUser.Text          = credUser;
            pwdCredentialPassword.Password  = credPwd;
            txtCredentialPassword.Text      = credPwd;

            // ALIS version
            switch (src.alisVersion)
            {
                case ALISVersion.Sapphire: cboAlisVersion.SelectedIndex = 1; break;
                case ALISVersion.DX:       cboAlisVersion.SelectedIndex = 2; break;
                default:                   cboAlisVersion.SelectedIndex = 0; break;
            }

            // Instance type
            string it = src.InstanceType ?? "";
            if      (it.Equals("LIVE",     StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 1;
            else if (it.Equals("PRE-PROD", StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 2;
            else if (it.Equals("UAT",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 3;
            else if (it.Equals("DEV",      StringComparison.OrdinalIgnoreCase)) cboInstanceType.SelectedIndex = 4;
            else                                                                 cboInstanceType.SelectedIndex = 0;

            // Copy name fields too — user can edit before saving
            txtStrName.Text     = src.strName     ?? "";
            txtStrFullName.Text = src.strFullName ?? "";

            // Reveal the fields divider now that fields are populated
            txtDividerLabel.Visibility = Visibility.Visible;
            txtStrName.Focus();
        }

        private void BtnParse_Click(object sender, RoutedEventArgs e)
        {
            string body = txtEmailBody.Text;
            if (string.IsNullOrWhiteSpace(body)) return;

            // --- Auto-fill from email body ---
            var serverMatch  = _serverRe.Match(body);
            var dbMatch      = _dbRe.Match(body);
            var urlMatch     = _urlRe.Match(body);
            var versionMatch = _versionRe.Match(body);

            if (serverMatch.Success)  txtServer.Text       = serverMatch.Groups[1].Value.Trim();
            if (dbMatch.Success)      txtDatabase.Text     = dbMatch.Groups[1].Value.Trim();
            if (versionMatch.Success) txtBuildVersion.Text = versionMatch.Groups[1].Value.Trim();

            // URL — strip path, keep origin only (https://host)
            if (urlMatch.Success) txtUrl.Text = urlMatch.Groups[1].Value.Trim();

            string parsedUrl = txtUrl.Text.ToLowerInvariant();
            string parsedVer = txtBuildVersion.Text.Trim();

            // InstanceType — driven by URL
            // Order: PROD(0), LIVE(1), PRE-PROD(2), UAT(3), DEV(4)
            if (parsedUrl.Contains("prod-alis-"))
                cboInstanceType.SelectedIndex = 0; // PROD
            else if (parsedUrl.Contains("test") || parsedUrl.Contains("uat"))
                cboInstanceType.SelectedIndex = 3; // UAT
            else
                cboInstanceType.SelectedIndex = 1; // LIVE

            // ALIS version — driven by version number prefix + URL keyword
            // DX:       version starts with 4.1.  OR url contains "dx"
            // Sapphire: version starts with 1.4.  AND url contains "sapphire"
            // Emerald:  version starts with 1.4.  AND url contains "emerald"  (default for 1.4.)
            bool verIs41  = parsedVer.StartsWith("4.1.");
            bool verIs14  = parsedVer.StartsWith("1.4.");
            bool urlHasDx       = parsedUrl.Contains("dx");
            bool urlHasSapphire = parsedUrl.Contains("sapphire");
            bool urlHasEmerald  = parsedUrl.Contains("emerald");

            if (verIs41 || urlHasDx)
                cboAlisVersion.SelectedIndex = 2; // DX
            else if (verIs14 && urlHasSapphire)
                cboAlisVersion.SelectedIndex = 1; // Sapphire
            else
                cboAlisVersion.SelectedIndex = 0; // Emerald

            // Reveal the fields divider now that fields are populated
            txtDividerLabel.Visibility = Visibility.Visible;

            // Auto-generate strName / strFullName suggestion
            string ver      = txtBuildVersion.Text;
            string instType = (cboInstanceType.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "";
            string alisVer  = (cboAlisVersion.SelectedItem  as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "";
            string suggestion = $"ALIS {alisVer} {Capitalize(instType)} {ver}".Trim();
            if (string.IsNullOrEmpty(txtStrName.Text))     txtStrName.Text     = suggestion;
            if (string.IsNullOrEmpty(txtStrFullName.Text)) txtStrFullName.Text = suggestion;
        }

        private void BtnAddInstance_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;

            if (_editMode)
                SaveEdit();
            else
                SaveNew();
        }

        private void SaveNew()
        {
            try
            {
                string filePath = GetFilePath();
                if (filePath == null) return;

                XDocument doc;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    doc = XDocument.Load(fs);

                // Duplicate check: same Server+Database or same non-N/A URL
                string newServer   = txtServer.Text.Trim();
                string newDatabase = txtDatabase.Text.Trim();
                string newUrl      = txtUrl.Text.Trim();

                var duplicate = doc.Root.Elements("Instance").FirstOrDefault(el =>
                {
                    bool sameDb = string.Equals((string)el.Element("strServer"),   newServer,   StringComparison.OrdinalIgnoreCase)
                               && string.Equals((string)el.Element("strDatabase"), newDatabase, StringComparison.OrdinalIgnoreCase);
                    bool sameUrl = !string.IsNullOrEmpty(newUrl)
                               && !newUrl.Equals("N/A", StringComparison.OrdinalIgnoreCase)
                               && string.Equals((string)el.Element("strURL"), newUrl, StringComparison.OrdinalIgnoreCase);
                    return sameDb || sameUrl;
                });

                if (duplicate != null)
                {
                    string existingName = (string)duplicate.Element("strFullName") ?? (string)duplicate.Element("strName") ?? "unknown";
                    MessageBox.Show(
                        $"An instance with the same Server/Database or URL already exists:\n\n\"{existingName}\"\n\nPlease edit that instance instead.",
                        "Duplicate Instance", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                doc.Root.Add(BuildXElement());
                doc.Save(filePath);

                InstanceDataService.Instance.ReloadInstances();

                MessageBox.Show(
                    "Instance '" + txtStrName.Text.Trim() + "' added to InstanceDB.\n\nThe dropdown will refresh automatically.",
                    "Instance Added", MessageBoxButton.OK, MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save instance:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void SaveEdit()
        {
            try
            {
                string filePath = GetFilePath();
                if (filePath == null) return;

                XDocument doc;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    doc = XDocument.Load(fs);

                var existing = !string.IsNullOrEmpty(_originalId)
                    ? doc.Root.Elements("Instance").FirstOrDefault(el => (string)el.Element("Id") == _originalId)
                    : null;

                if (existing == null)
                    existing = doc.Root.Elements("Instance")
                        .FirstOrDefault(el => (string)el.Element("strURL") == _originalStrUrl);

                if (existing == null)
                {
                    MessageBox.Show("Could not find instance to update.\nIt may have been deleted or moved.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Duplicate check: same Server+Database or same non-N/A URL on a DIFFERENT instance
                string newServer   = txtServer.Text.Trim();
                string newDatabase = txtDatabase.Text.Trim();
                string newUrl      = txtUrl.Text.Trim();

                var duplicate = doc.Root.Elements("Instance").FirstOrDefault(el =>
                {
                    if ((string)el.Element("Id") == _originalId) return false; // skip self
                    bool sameDb = string.Equals((string)el.Element("strServer"),   newServer,   StringComparison.OrdinalIgnoreCase)
                               && string.Equals((string)el.Element("strDatabase"), newDatabase, StringComparison.OrdinalIgnoreCase);
                    bool sameUrl = !string.IsNullOrEmpty(newUrl)
                               && !newUrl.Equals("N/A", StringComparison.OrdinalIgnoreCase)
                               && string.Equals((string)el.Element("strURL"), newUrl, StringComparison.OrdinalIgnoreCase);
                    return sameDb || sameUrl;
                });

                if (duplicate != null)
                {
                    string existingName = (string)duplicate.Element("strFullName") ?? (string)duplicate.Element("strName") ?? "unknown";
                    MessageBox.Show(
                        $"Another instance with the same Server/Database or URL already exists:\n\n\"{existingName}\"\n\nPlease use a unique Server/Database combination or URL.",
                        "Duplicate Instance", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                // Replace in-place, preserving position in the list
                existing.ReplaceWith(BuildXElement());
                doc.Save(filePath);

                InstanceDataService.Instance.ReloadInstances();

                MessageBox.Show(
                    "Instance '" + txtStrName.Text.Trim() + "' updated successfully.\n\nThe dropdown will refresh automatically.",
                    "Instance Updated", MessageBoxButton.OK, MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update instance:\n" + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private string GetFilePath()
        {
            string filePath = ConfigurationManager.AppSettings["InstanceDbPath"];
            if (string.IsNullOrWhiteSpace(filePath))
                filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "InstanceDB.xml");
            filePath = Environment.ExpandEnvironmentVariables(filePath);

            if (!File.Exists(filePath))
            {
                MessageBox.Show("InstanceDB.xml not found at:\n" + filePath, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            return filePath;
        }

        private XElement BuildXElement()
        {
            string alisVer  = (cboAlisVersion.SelectedItem  as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "DX";
            string instType = (cboInstanceType.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content?.ToString() ?? "PROD";

            string id = !string.IsNullOrEmpty(_originalId) ? _originalId : Guid.NewGuid().ToString();

            return new XElement("Instance",
                new XElement("Id",                 id),
                new XElement("flg_active",         chkActive.IsChecked == true ? "true" : "false"),
                new XElement("strName",             txtStrName.Text.Trim()),
                new XElement("strFullName",         txtStrFullName.Text.Trim()),
                new XElement("strServer",           txtServer.Text.Trim()),
                new XElement("strDatabase",         txtDatabase.Text.Trim()),
                new XElement("strUserId",           txtUserId.Text.Trim()),
                new XElement("strPassword",         pwdPassword.Password.Trim()),
                new XElement("VpnRequired",         chkVpnRequired.IsChecked == true ? "true" : "false"),
                new XElement("alisVersion",         alisVer),
                new XElement("InstanceType",        instType),
                new XElement("strURL",              txtUrl.Text.Trim()),
                new XElement("strCredentials",      txtCredentialUser.Text.Trim() + "/" + pwdCredentialPassword.Password.Trim()),
                new XElement("strIMName",           txtImName.Text.Trim()),
                new XElement("strBuildVersion",     txtBuildVersion.Text.Trim()),
                new XElement("strBuildReleaseDate", txtBuildReleaseDate.Text.Trim())
            );
        }

        private static readonly HttpClient _httpClient = CreateHttpClient();
        public  static HttpClient SharedHttpClient => _httpClient;

        private static HttpClient CreateHttpClient()
        {
            // .NET 4.8 defaults to TLS 1.0; force TLS 1.2+ for modern ALIS instances
            System.Net.ServicePointManager.SecurityProtocol =
                System.Net.SecurityProtocolType.Tls12 |
                System.Net.SecurityProtocolType.Tls11 |
                System.Net.SecurityProtocolType.Tls;
            return new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        }

        private async void BtnFetchVersion_Click(object sender, RoutedEventArgs e)
        {
            string rawUrl = txtUrl.Text.Trim();
            string baseUrl;
            try { baseUrl = new Uri(rawUrl).GetLeftPart(UriPartial.Authority); }
            catch { baseUrl = rawUrl.TrimEnd('/'); }
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                MessageBox.Show("Enter a URL first.", "No URL", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            btnFetchVersion.IsEnabled = false;
            btnFetchVersion.Content = "...";
            try
            {
                string apiUrl = baseUrl + "/ALIS.Common/API/SystemParameters/GetBuildVersion";
                string json   = await _httpClient.GetStringAsync(apiUrl);
                var mVer  = Regex.Match(json, @"""build_version""\s*:\s*""([\d.]+)""");
                var mDate = Regex.Match(json, @"""build_version_dt""\s*:\s*""([^""]+)""");
                if (mVer.Success)
                {
                    txtBuildVersion.Text = mVer.Groups[1].Value;
                    if (mDate.Success) txtBuildReleaseDate.Text = mDate.Groups[1].Value;
                }
                else
                    MessageBox.Show(
                        "API responded but 'build_version' key not found.\n\nRaw response:\n" +
                        json.Substring(0, Math.Min(300, json.Length)),
                        "Parse Error", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Could not fetch version.\n\nURL tried:\n" +
                    baseUrl + "/ALIS.Common/API/SystemParameters/GetBuildVersion\n\nError:\n" + ex.Message,
                    "Fetch Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                btnFetchVersion.IsEnabled = true;
                btnFetchVersion.Content = "Fetch";
            }
        }

        private bool Validate()
        {
            if (string.IsNullOrWhiteSpace(txtStrName.Text))     { MessageBox.Show("Name is required.");     return false; }
            if (string.IsNullOrWhiteSpace(txtServer.Text))      { MessageBox.Show("Server is required.");   return false; }
            if (string.IsNullOrWhiteSpace(txtDatabase.Text))    { MessageBox.Show("Database is required."); return false; }
            if (string.IsNullOrWhiteSpace(pwdPassword.Password)) { MessageBox.Show("Password is required."); return false; }
            return true;
        }

        private bool _pwdVisible = false;

        private void BtnTogglePwd_Click(object sender, RoutedEventArgs e)
        {
            _pwdVisible = !_pwdVisible;
            if (_pwdVisible)
            {
                txtPassword.Text    = pwdPassword.Password;
                txtPassword.Visibility  = Visibility.Visible;
                pwdPassword.Visibility  = Visibility.Collapsed;
                txtEyeIcon.Text = "🙈";
            }
            else
            {
                pwdPassword.Password   = txtPassword.Text;
                pwdPassword.Visibility = Visibility.Visible;
                txtPassword.Visibility = Visibility.Collapsed;
                txtEyeIcon.Text = "👁";
            }
        }

        private void PwdPassword_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_pwdVisible) txtPassword.Text = pwdPassword.Password;
        }

        private bool _credPwdVisible = false;

        private void BtnToggleCredPwd_Click(object sender, RoutedEventArgs e)
        {
            _credPwdVisible = !_credPwdVisible;
            if (_credPwdVisible)
            {
                txtCredentialPassword.Text       = pwdCredentialPassword.Password;
                txtCredentialPassword.Visibility = Visibility.Visible;
                pwdCredentialPassword.Visibility = Visibility.Collapsed;
                txtCredEyeIcon.Text = "🙈";
            }
            else
            {
                pwdCredentialPassword.Password   = txtCredentialPassword.Text;
                pwdCredentialPassword.Visibility = Visibility.Visible;
                txtCredentialPassword.Visibility = Visibility.Collapsed;
                txtCredEyeIcon.Text = "👁";
            }
        }

        private void PwdCredentialPassword_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (!_credPwdVisible) txtCredentialPassword.Text = pwdCredentialPassword.Password;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private static string Capitalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            return char.ToUpper(s[0]) + s.Substring(1).ToLower();
        }
    }
}
