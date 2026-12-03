namespace SignalClassifier.Workbench;

public sealed class SettingsForm : Form
{
    public SettingsForm(AppSettings settings)
    {
        Text = "Decoder settings";
        ClientSize = new Size(680, 245);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16),
            ColumnCount = 3, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var executable = new TextBox { Text = settings.DecoderExecutablePath, Dock = DockStyle.Fill };
        var folder = new TextBox { Text = settings.DecodedOutputFolder, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = "DSD-FME executable", AutoSize = true }, 0, 0);
        layout.Controls.Add(executable, 1, 0);
        var browseExe = new Button { Text = "Browse...", AutoSize = true };
        browseExe.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Filter = "DSD-FME executable|dsd-fme.exe|Executable files|*.exe" };
            if (dialog.ShowDialog(this) == DialogResult.OK) executable.Text = dialog.FileName;
        };
        layout.Controls.Add(browseExe, 2, 0);
        layout.Controls.Add(new Label { Text = "Results folder", AutoSize = true }, 0, 1);
        layout.Controls.Add(folder, 1, 1);
        var browseFolder = new Button { Text = "Browse...", AutoSize = true };
        browseFolder.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog();
            if (dialog.ShowDialog(this) == DialogResult.OK) folder.Text = dialog.SelectedPath;
        };
        layout.Controls.Add(browseFolder, 2, 1);
        var note = new Label { AutoSize = true, MaximumSize = new Size(620, 0),
            Text = "Install the official portable backend with Install-Decoder.ps1. Leave the executable path blank for automatic discovery. Keep its DLLs together. Encrypted voice is not decoded. Results include decoded voice and the backend's frame/data log." };
        layout.Controls.Add(note, 0, 2);
        layout.SetColumnSpan(note, 3);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        var save = new Button { Text = "Save", AutoSize = true };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
        save.Click += (_, _) =>
        {
            var previousExecutable = settings.DecoderExecutablePath;
            var previousFolder = settings.DecodedOutputFolder;
            try
            {
                var path = executable.Text.Trim();
                if (path.Length > 0 && !File.Exists(path))
                    throw new FileNotFoundException("Select an existing DSD-FME executable.", path);
                var output = folder.Text.Trim();
                if (output.Length > 0) output = Path.GetFullPath(output);
                settings.DecoderExecutablePath = path;
                settings.DecodedOutputFolder = output;
                settings.Save();
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                settings.DecoderExecutablePath = previousExecutable;
                settings.DecodedOutputFolder = previousFolder;
                MessageBox.Show(this, ex.Message, "Settings not saved", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        buttons.Controls.AddRange([save, cancel]);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 3);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
    }
}
