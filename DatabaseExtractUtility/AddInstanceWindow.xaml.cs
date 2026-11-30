using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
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

        public AddInstanceWindow()
        {
            InitializeComponent();
        }

        public AddInstanceWindow(Instance instanceToEdit)
        {
            InitializeComponent();

            _editMode = true;
            _originalStrUrl = instanceToEdit.strURL ?? "";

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
            txtPassword.Text    = instanceToEdit.strPassword ?? "";
            txtUrl.Text         = instanceToEdit.strURL ?? "";
            txtBuildVersion.Text = instanceToEdit.strBuildVersion ?? "";
            txtImName.Text      = instanceToEdit.strIMName ?? "";
            txtCredentials.Text = instanceToEdit.strCredentials ?? "";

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
            if (urlMatch.Success)     txtUrl.Text          = urlMatch.Groups[1].Value.Trim();

            // InstanceType from subject / body keywords
            if (Regex.IsMatch(body, @"Pre-?Production", RegexOptions.IgnoreCase))
                cboInstanceType.SelectedIndex = 1; // PRE-PROD
            else if (Regex.IsMatch(body, @"\bProduction\b", RegexOptions.IgnoreCase))
                cboInstanceType.SelectedIndex = 0; // PROD
            else if (Regex.IsMatch(body, @"\bUAT\b",        RegexOptions.IgnoreCase))
                cboInstanceType.SelectedIndex = 2; // UAT
            else
                cboInstanceType.SelectedIndex = 3; // DEV

            // ALIS version
            if      (Regex.IsMatch(body, @"\bDX\b",       RegexOptions.IgnoreCase)) cboAlisVersion.SelectedIndex = 2;
            else if (Regex.IsMatch(body, @"\bSapphire\b", RegexOptions.IgnoreCase)) cboAlisVersion.SelectedIndex = 1;
            else                                                                     cboAlisVersion.SelectedIndex = 0;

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

                var existing = doc.Root.Elements("Instance")
                    .FirstOrDefault(el => (string)el.Element("strURL") == _originalStrUrl);

                if (existing == null)
                {
                    MessageBox.Show("Could not find instance with URL:\n" + _originalStrUrl, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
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

            return new XElement("Instance",
                new XElement("flg_active",         chkActive.IsChecked == true ? "true" : "false"),
                new XElement("strName",             txtStrName.Text.Trim()),
                new XElement("strFullName",         txtStrFullName.Text.Trim()),
                new XElement("strServer",           txtServer.Text.Trim()),
                new XElement("strDatabase",         txtDatabase.Text.Trim()),
                new XElement("strUserId",           txtUserId.Text.Trim()),
                new XElement("strPassword",         txtPassword.Text.Trim()),
                new XElement("VpnRequired",         chkVpnRequired.IsChecked == true ? "true" : "false"),
                new XElement("alisVersion",         alisVer),
                new XElement("InstanceType",        instType),
                new XElement("strURL",              txtUrl.Text.Trim()),
                new XElement("strCredentials",      txtCredentials.Text.Trim()),
                new XElement("strIMName",           txtImName.Text.Trim()),
                new XElement("strBuildVersion",     txtBuildVersion.Text.Trim()),
                new XElement("strBuildReleaseDate", txtBuildReleaseDate.Text.Trim())
            );
        }

        private static readonly HttpClient _httpClient = CreateHttpClient();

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
            string baseUrl = txtUrl.Text.Trim().TrimEnd('/');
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
            if (string.IsNullOrWhiteSpace(txtPassword.Text))    { MessageBox.Show("Password is required."); return false; }
            return true;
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
