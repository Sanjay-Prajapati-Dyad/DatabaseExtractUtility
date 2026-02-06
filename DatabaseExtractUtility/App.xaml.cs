using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace DatabaseExtractUtility
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            try
            {
                RegisterUnhandledExceptionHandler();
                //if (!(Environment.MachineName == "SPRAJAPATI" || Environment.MachineName == "MRPPATEL" || Environment.MachineName == "JSPATEL"
                // || Environment.MachineName == "MAPATEL" || Environment.MachineName == "BSHINGALA" || Environment.MachineName == "KCHODVADIYA"
                //  || Environment.MachineName == "BBPRAJAPATI" || Environment.MachineName == "SBHAVNANI" || Environment.MachineName == "NSADHU"
                //  || Environment.MachineName == "RBHUVA" || Environment.MachineName == "JPANCHAL" || Environment.MachineName == "AVEGAD"
                //  || Environment.MachineName == "JRPATEL" || Environment.MachineName == "RTHAKKAR" || Environment.MachineName == "HPVADHER-LT"))
                //{
                //    MessageBox.Show("Access Denied. Please contact Sanjay Prajapati", "Unauthorized", MessageBoxButton.OK, MessageBoxImage.Stop);
                //    Environment.Exit(0);
                //}
                new MainWindow().Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{Environment.NewLine}An unexpected exception occurred while processing your request. We apologize for any inconvenience this may have caused and appreciate your understanding. If you have any additional information or details about the context in which the exception occurred, please feel free to share it with us. Thank you for your patience and cooperation.{Environment.NewLine}{Environment.NewLine}Exception Message: {ex.Message}{Environment.NewLine}{Environment.NewLine}Exception Stack Trace: {ex.StackTrace}{Environment.NewLine}{Environment.NewLine}Inner Exception Message: {(ex.InnerException != null ? ex.InnerException.Message : "N/A")}{Environment.NewLine}{Environment.NewLine}Inner Exception Stack Trace: {(ex.InnerException != null ? ex.InnerException.StackTrace : "N/A")}{Environment.NewLine}{Environment.NewLine}Base Exception Message: {(ex.GetBaseException() != null ? ex.GetBaseException().Message : "N/A")}{Environment.NewLine}{Environment.NewLine}Base Exception Stack Trace: {(ex.GetBaseException() != null ? ex.GetBaseException().StackTrace : "N/A")}", "Exception 34A27B92-D6DA-4310-BFEE-94D00F62C674", MessageBoxButton.OK, MessageBoxImage.Error);
                Environment.Exit(0);
            }
        }

        private void RegisterUnhandledExceptionHandler()
        {
            Action<Exception, string> UnhandledExceptionAction = delegate (Exception ex, string LoggerID)
            {
                try
                {
                    MessageBox.Show($"{Environment.NewLine}An unexpected exception occurred while processing your request. We apologize for any inconvenience this may have caused and appreciate your understanding. If you have any additional information or details about the context in which the exception occurred, please feel free to share it with us. Thank you for your patience and cooperation.{Environment.NewLine}{Environment.NewLine}Exception Message: {ex.Message}{Environment.NewLine}{Environment.NewLine}Exception Stack Trace: {ex.StackTrace}{Environment.NewLine}{Environment.NewLine}Inner Exception Message: {(ex.InnerException != null ? ex.InnerException.Message : "N/A")}{Environment.NewLine}{Environment.NewLine}Inner Exception Stack Trace: {(ex.InnerException != null ? ex.InnerException.StackTrace : "N/A")}{Environment.NewLine}{Environment.NewLine}Base Exception Message: {(ex.GetBaseException() != null ? ex.GetBaseException().Message : "N/A")}{Environment.NewLine}{Environment.NewLine}Base Exception Stack Trace: {(ex.GetBaseException() != null ? ex.GetBaseException().StackTrace : "N/A")}", $"Exception {LoggerID}", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                catch { }
                finally
                {
                    Environment.Exit(0);
                }
            };

            // Unhandled Exception [from all thread in AppDomain.]
            AppDomain.CurrentDomain.UnhandledException += delegate (object sender, UnhandledExceptionEventArgs e) { UnhandledExceptionAction(e.ExceptionObject as Exception, "C58447D6-911B-49F6-8999-9F23810E0270"); };

            // Unhandled Exception [from a single specific UI dispatcher thread.]
            Dispatcher.UnhandledException += delegate (object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) { UnhandledExceptionAction(e.Exception, "FADE5B9A-FEC6-4BB5-891B-48CD6919569F"); e.Handled = true; };

            // Unhandled Exception [from the main UI dispatcher thread in WPF application.]
            this.DispatcherUnhandledException += delegate (object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e) { UnhandledExceptionAction(e.Exception, "A9552CD1-6F01-4140-A93D-DA4BB098957E"); e.Handled = true; };

            // Unhandled Exception [from within each AppDomain that uses a task scheduler for asynchronous operations.]
            TaskScheduler.UnobservedTaskException += delegate (object sender, UnobservedTaskExceptionEventArgs e) { UnhandledExceptionAction(e.Exception, "70192C9B-8886-4FFD-BA67-24DDC2E89F45"); };
        }
    }
}
