using System;
using System.Windows;

namespace DatabaseExtractUtility
{
    public partial class EnvironmentWindow : Window
    {
        public EnvironmentWindow()
        {
            InitializeComponent();
            LoadValues();
        }

        private void LoadValues()
        {
            txtServer.Text   = GetVar("AIPDLC_SQL_MCP_DB_SERVER");
            txtDbName.Text   = GetVar("AIPDLC_SQL_MCP_DB_NAME");
            txtUser.Text     = GetVar("AIPDLC_SQL_MCP_DB_USER");
            txtPassword.Text = GetVar("AIPDLC_SQL_MCP_DB_PASSWORD");
            txtPort.Text     = GetVar("AIPDLC_SQL_MCP_DB_PORT");
            txtAuthType.Text = GetVar("AIPDLC_SQL_MCP_AUTH_TYPE");
        }

        private static string GetVar(string name)
        {
            var val = Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);
            return string.IsNullOrEmpty(val) ? "(not set)" : val;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}
