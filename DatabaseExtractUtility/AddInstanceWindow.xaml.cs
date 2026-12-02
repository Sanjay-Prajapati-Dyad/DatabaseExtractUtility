using System.Windows;

namespace DatabaseExtractUtility
{
    public partial class AddInstanceWindow : Window
    {
        public AddInstanceWindow()
        {
            InitializeComponent();
            instanceForm.LoadForAdd();
            instanceForm.Saved     += (s, e) => { DialogResult = true;  Close(); };
            instanceForm.Cancelled += (s, e) => { DialogResult = false; Close(); };
        }

        public AddInstanceWindow(string defaultUserId, string defaultPassword)
        {
            InitializeComponent();
            instanceForm.LoadForAdd(defaultUserId, defaultPassword);
            instanceForm.Saved     += (s, e) => { DialogResult = true;  Close(); };
            instanceForm.Cancelled += (s, e) => { DialogResult = false; Close(); };
        }

        public AddInstanceWindow(Instance instanceToEdit)
        {
            InitializeComponent();
            Title = "Edit Instance";
            instanceForm.LoadForEdit(instanceToEdit);
            instanceForm.Saved     += (s, e) => { DialogResult = true;  Close(); };
            instanceForm.Cancelled += (s, e) => { DialogResult = false; Close(); };
        }
    }
}
