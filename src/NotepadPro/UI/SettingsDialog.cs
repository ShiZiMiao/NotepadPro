namespace NotepadPro.UI
{
    /// <summary>Modal options dialog (font, indentation, theme, language, session).</summary>
    public class SettingsDialog : Form
    {
        public string FontName { get; private set; } = "Consolas";
        public int FontSize { get; private set; } = 11;
        public int TabWidth { get; private set; } = 4;
        public bool UseSpaces { get; private set; } = true;
        public AppTheme Theme { get; private set; } = AppTheme.Light;
        public UiLanguage Language { get; private set; } = UiLanguage.Auto;
        public bool RememberSession { get; private set; } = true;

        private readonly ComboBox _fontCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly NumericUpDown _size = new() { Minimum = 6, Maximum = 48, Width = 60 };
        private readonly NumericUpDown _tabWidth = new() { Minimum = 1, Maximum = 16, Width = 60 };
        private readonly CheckBox _useSpaces = new() { AutoSize = true };
        private readonly ComboBox _theme = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        private readonly CheckBox _remember = new() { AutoSize = true };

        public SettingsDialog(AppSettings settings)
        {
            Text = L.Get("settings.title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            // Lay out in 96-DPI logical units; WinForms scales the form and its
            // controls to the current Windows display scaling (125%, 150%, ...).
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9f);

            foreach (var family in FontFamily.Families)
            {
                if (family.IsStyleAvailable(FontStyle.Regular)) _fontCombo.Items.Add(family.Name);
            }
            _fontCombo.SelectedItem = settings.FontName;
            if (_fontCombo.SelectedIndex < 0) _fontCombo.Text = settings.FontName;
            _size.Value = Math.Clamp(settings.FontSize, 6, 48);
            _tabWidth.Value = Math.Clamp(settings.TabWidth, 1, 16);
            _useSpaces.Text = L.Get("settings.usespaces");
            _useSpaces.Checked = settings.UseSpaces;
            _theme.Items.AddRange(new object[] { L.Get("settings.theme.light"), L.Get("settings.theme.dark") });
            _theme.SelectedIndex = settings.Theme == AppTheme.Dark ? 1 : 0;
            _language.Items.AddRange(new object[]
            {
                L.Get("settings.language.auto"), "中文（简体）", "English"
            });
            _language.SelectedIndex = (int)settings.Language;
            _remember.Text = L.Get("settings.remember");
            _remember.Checked = settings.RememberSession;

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Padding = new Padding(18, 14, 18, 14)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            int row = 0;
            void Row(Control label, Control input)
            {
                label.AutoSize = true;
                label.Anchor = AnchorStyles.Left;
                label.Margin = new Padding(0, 0, 18, 8);
                input.Margin = new Padding(0, 0, 0, 8);
                layout.Controls.Add(label, 0, row);
                layout.Controls.Add(input, 1, row);
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                row++;
            }

            void CheckRow(Control box)
            {
                box.Anchor = AnchorStyles.Left;
                box.Margin = new Padding(0, 0, 0, 8);
                layout.Controls.Add(box, 1, row);
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                row++;
            }

            Row(new Label { Text = L.Get("settings.font") }, _fontCombo);
            Row(new Label { Text = L.Get("settings.fontsize") }, _size);
            Row(new Label { Text = L.Get("settings.tabwidth") }, _tabWidth);
            CheckRow(_useSpaces);
            Row(new Label { Text = L.Get("settings.theme") }, _theme);
            Row(new Label { Text = L.Get("settings.language") }, _language);
            CheckRow(_remember);

            var ok = new Button
            {
                Text = L.Get("dialog.ok"),
                DialogResult = DialogResult.OK,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(88, 27)
            };
            var cancel = new Button
            {
                Text = L.Get("dialog.cancel"),
                DialogResult = DialogResult.Cancel,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(88, 27)
            };
            var buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 8, 0, 0)
            };
            ok.Margin = new Padding(0, 0, 8, 0);
            cancel.Margin = new Padding(0);
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            layout.Controls.Add(buttons, 0, row);
            layout.SetColumnSpan(buttons, 2);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Controls.Add(layout);
            // Assign the 96-DPI baseline after the controls exist so WinForms
            // scales them and the dialog to the current display DPI.
            AutoScaleDimensions = new SizeF(96F, 96F);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && DialogResult != DialogResult.OK)
            {
                base.OnFormClosing(e);
                return;
            }
            if (DialogResult == DialogResult.OK)
            {
                FontName = _fontCombo.SelectedItem as string ?? _fontCombo.Text;
                FontSize = (int)_size.Value;
                TabWidth = (int)_tabWidth.Value;
                UseSpaces = _useSpaces.Checked;
                Theme = _theme.SelectedIndex == 1 ? AppTheme.Dark : AppTheme.Light;
                Language = (UiLanguage)Math.Max(0, _language.SelectedIndex);
                RememberSession = _remember.Checked;
            }
            base.OnFormClosing(e);
        }
    }
}
