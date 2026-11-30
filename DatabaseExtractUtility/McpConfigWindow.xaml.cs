using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using DatabaseExtractUtility.Services;

namespace DatabaseExtractUtility
{
    public partial class McpConfigWindow : Window
    {
        private Instance _selected;

        public McpConfigWindow()
        {
            InitializeComponent();
            LoadInstances();
        }

        private void LoadInstances()
        {
            List<Instance> instances = InstanceDataService.Instance.GetActiveInstances();
            cboInstance.ItemsSource = instances;
        }

        private void CboInstance_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selected = cboInstance.SelectedItem as Instance;
            if (_selected == null)
            {
                txtMcpServer.Text = string.Empty;
                txtMcpName.Text = string.Empty;
                txtMcpUser.Text = string.Empty;
                txtMcpPassword.Text = string.Empty;
                btnSetMcp.IsEnabled = false;
                return;
            }

            txtMcpServer.Text = _selected.strServer;
            txtMcpName.Text = _selected.strDatabase;
            txtMcpUser.Text = _selected.strUserId;
            txtMcpPassword.Text = _selected.strPassword;
            btnSetMcp.IsEnabled = true;
        }

        private void BtnSetMcp_Click(object sender, RoutedEventArgs e)
        {
            if (_selected == null) return;

            try
            {
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_SERVER",   _selected.strServer,   EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_NAME",     _selected.strDatabase, EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_USER",     _selected.strUserId,   EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_PASSWORD", _selected.strPassword, EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_DB_PORT",     "1433",                EnvironmentVariableTarget.User);
                Environment.SetEnvironmentVariable("AIPDLC_SQL_MCP_AUTH_TYPE",   "sql",                 EnvironmentVariableTarget.User);

                MessageBox.Show(
                    $"MCP environment variables updated for:\n{_selected.strFullName}\n\nRestart Claude Code for changes to take effect.",
                    "MCP Config Applied",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to set environment variables:\n{ex.Message}",
                    "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
