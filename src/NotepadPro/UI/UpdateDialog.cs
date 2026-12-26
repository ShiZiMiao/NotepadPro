using System.Diagnostics;
using System.IO;

namespace NotepadPro.UI
{
    /// <summary>
    /// Shows the latest release notes and downloads/runs the GitHub release
    /// installer when the user chooses to update.
    /// </summary>
    public class UpdateDialog : Form
    {
        private readonly UpdateService _service;
        private readonly UpdateInfo _info;
        private readonly Label _versionLabel = new() { AutoSize = true };
        private readonly TextBox _notes = new()
        {
            Multiline = true,
            ReadOnly = true,
            WordWrap = true,
            ScrollBars = ScrollBars.Vertical,
            Size = new Size(420, 150),
            TabStop = false,
            BackColor = SystemColors.Window
        };
        private readonly ProgressBar _progress = new()
        {
            Style = ProgressBarStyle.Continuous,
            Minimum = 0,
            Maximum = 100,
            Size = new Size(420, 16),
            Visible = false
        };
        private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(420, 0) };
        private readonly Button _install = new() { AutoSize = true };
        private readonly Button _openPage = new() { AutoSize = true };
        private readonly Button _close = new() { AutoSize = true };
        private CancellationTokenSource? _cts;
        private bool _busy;

        /// <summary>True when the dialog closed after the user chose to run the installer.</summary>
        public bool InstallRequested { get; private set; }

        /// <summary>Path of the downloaded installer once the download succeeds.</summary>
        public string? DownloadedInstallerPath { get; private set; }

        public UpdateDialog(UpdateService service, UpdateInfo info, Version currentVersion)
        {
            _service = service;
            _info = info;

            Text = L.Get("update.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9f);

            string current = UpdateService.NormalizeVersion(currentVersion).ToString(3);
            _versionLabel.Text = string.Format(L.Get("update.available"), info.DisplayVersion, current);
            _versionLabel.Font = new Font(Font, FontStyle.Bold);
            _versionLabel.Margin = new Padding(0, 0, 0, 8);

            var notesText = info.ReleaseNotes.Trim();
            notesText = notesText.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
            _notes.Text = notesText.Length == 0 ? L.Get("update.nonotes") : notesText;
            _notes.Margin = new Padding(0, 0, 0, 8);

            _progress.Margin = new Padding(0, 0, 0, 6);

            _status.Text = info.Installer == null ? L.Get("update.noinstaller") : string.Empty;
            _status.MinimumSize = new Size(420, 20);
            _status.Margin = new Padding(0, 0, 0, 8);

            _install.Text = L.Get("update.install");
            _openPage.Text = L.Get("update.openrelease");
            _close.Text = L.Get("update.close");
            foreach (var button in new[] { _install, _openPage, _close })
            {
                button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                button.MinimumSize = new Size(88, 27);
            }
            _install.Visible = info.Installer != null;

            _install.Click += async (_, _) => await StartDownloadAsync();
            _openPage.Click += (_, _) => OpenReleasePage();
            _close.Click += (_, _) =>
            {
                if (_busy)
                {
                    _cts?.Cancel();
                    return;
                }
                DialogResult = DialogResult.Cancel;
                Close();
            };

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(18, 14, 18, 14)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var notesLabel = new Label
            {
                Text = L.Get("update.noteslabel"),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 4)
            };
            layout.Controls.Add(_versionLabel, 0, 0);
            layout.Controls.Add(notesLabel, 0, 1);
            layout.Controls.Add(_notes, 0, 2);
            layout.Controls.Add(_progress, 0, 3);
            layout.Controls.Add(_status, 0, 4);

            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 4, 0, 0)
            };
            _install.Margin = new Padding(0, 0, 8, 0);
            _openPage.Margin = new Padding(0, 0, 8, 0);
            _close.Margin = new Padding(0);
            buttons.Controls.Add(_install);
            buttons.Controls.Add(_openPage);
            buttons.Controls.Add(_close);
            layout.Controls.Add(buttons, 0, 5);
            for (int i = 0; i < 6; i++)
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Controls.Add(layout);
            AutoScaleDimensions = new SizeF(96F, 96F);
            AcceptButton = info.Installer != null ? _install : _openPage;
            CancelButton = _close;
        }

        private async Task StartDownloadAsync()
        {
            if (_busy || _info.Installer is not { } installer) return;
            _busy = true;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _install.Enabled = false;
            _openPage.Enabled = false;
            _close.Text = L.Get("update.cancel");
            _progress.Value = 0;
            _progress.Visible = true;
            _status.Text = string.Format(L.Get("update.downloading"), 0);

            try
            {
                var directory = Path.Combine(Path.GetTempPath(), "NotepadPro-Update");
                var fileName = Path.GetFileName(installer.Name);
                if (string.IsNullOrWhiteSpace(fileName))
                    fileName = $"NotepadPro-Setup-{_info.DisplayVersion}.exe";
                var destination = Path.Combine(directory, fileName);

                var progress = new Progress<int>(percent =>
                {
                    if (IsDisposed || !_busy) return;
                    int value = Math.Clamp(percent, 0, 100);
                    _progress.Value = value;
                    _status.Text = string.Format(L.Get("update.downloading"), value);
                });

                await _service.DownloadInstallerAsync(_info, destination, progress, cts.Token);
                if (IsDisposed) return;

                _busy = false;
                DownloadedInstallerPath = destination;
                _progress.Value = 100;
                _status.Text = L.Get("update.downloaded");

                var answer = MessageBox.Show(
                    this,
                    string.Format(L.Get("update.ready.body"), destination),
                    L.Get("update.ready.title"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer == DialogResult.Yes)
                {
                    InstallRequested = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    _progress.Visible = false;
                    _status.Text = L.Get("update.cancelled");
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    _progress.Visible = false;
                    _status.Text = L.Get("update.downloadfailed.short");
                    MessageBox.Show(
                        this,
                        string.Format(L.Get("update.downloadfailed"), ex.Message),
                        L.Get("update.title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
            finally
            {
                _busy = false;
                if (ReferenceEquals(_cts, cts)) _cts = null;
                cts.Dispose();
                if (!IsDisposed)
                {
                    _install.Enabled = _info.Installer != null;
                    _openPage.Enabled = true;
                    _close.Text = L.Get("update.close");
                }
            }
        }

        private void OpenReleasePage()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _info.ReleaseUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    string.Format(L.Get("update.openfailed"), ex.Message),
                    L.Get("update.title"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _cts?.Cancel();
            base.OnFormClosing(e);
        }
    }
}
