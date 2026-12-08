namespace Server
{
    public partial class ChangePasswordDialog : Form
    {
        public ChangePasswordDialog()
        {
            InitializeComponent();
            // Crystal Admin UI localization V1
            global::Server.MirForms.AdminUi.Attach(this, "ChangePasswordDialog");

            PasswordTextBox.MaxLength = Globals.MaxPasswordLength;
        }
    }
}
