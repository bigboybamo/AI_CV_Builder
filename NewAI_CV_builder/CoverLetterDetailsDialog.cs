namespace NewAI_CV_builder
{
    internal sealed class CoverLetterDetailsDialog : Form
    {
        private readonly TextBox _companyNameTextBox;
        private readonly TextBox _hiringManagerTextBox;
        private readonly TextBox _positionTitleTextBox;

        public CoverLetterDetailsDialog(
            string? companyName,
            string? hiringManagerName,
            string? positionTitle)
        {
            Text = "Cover Letter Details";
            AccessibleName = "Cover letter details";
            ClientSize = new Size(480, 262);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            var layout = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                Padding = new Padding(18),
                RowCount = 5
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            var guidanceLabel = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                ForeColor = Color.FromArgb(75, 85, 99),
                Text = "Both fields are optional. If left blank, the app will use details that are clearly stated in the job description and fall back to ‘Dear Hiring Manager’."
            };
            layout.Controls.Add(guidanceLabel, 0, 0);
            layout.SetColumnSpan(guidanceLabel, 2);

            var companyLabel = NewFieldLabel("Company name");
            _companyNameTextBox = new TextBox
            {
                AccessibleName = "Company name",
                Dock = DockStyle.Fill,
                PlaceholderText = "e.g. Contoso",
                Text = companyName ?? string.Empty
            };
            layout.Controls.Add(companyLabel, 0, 1);
            layout.Controls.Add(_companyNameTextBox, 1, 1);

            var positionTitleLabel = NewFieldLabel("Position title");
            _positionTitleTextBox = new TextBox
            {
                AccessibleName = "Position title",
                Dock = DockStyle.Fill,
                PlaceholderText = "e.g. Senior Platform Engineer",
                Text = positionTitle ?? string.Empty
            };
            layout.Controls.Add(positionTitleLabel, 0, 2);
            layout.Controls.Add(_positionTitleTextBox, 1, 2);

            var hiringManagerLabel = NewFieldLabel("Hiring manager");
            _hiringManagerTextBox = new TextBox
            {
                AccessibleName = "Hiring manager name",
                Dock = DockStyle.Fill,
                PlaceholderText = "e.g. Jane Smith",
                Text = hiringManagerName ?? string.Empty
            };
            layout.Controls.Add(hiringManagerLabel, 0, 3);
            layout.Controls.Add(_hiringManagerTextBox, 1, 3);

            var generateButton = new Button
            {
                BackColor = Color.FromArgb(79, 70, 229),
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.White,
                Text = "Generate",
                Width = 100,
                Height = 32
            };
            generateButton.FlatAppearance.BorderSize = 0;

            var cancelButton = new Button
            {
                DialogResult = DialogResult.Cancel,
                Text = "Cancel",
                Width = 90,
                Height = 32
            };

            var buttonPanel = new FlowLayoutPanel
            {
                AutoSize = true,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 6, 0, 0)
            };
            buttonPanel.Controls.Add(generateButton);
            buttonPanel.Controls.Add(cancelButton);
            layout.Controls.Add(buttonPanel, 0, 4);
            layout.SetColumnSpan(buttonPanel, 2);

            AcceptButton = generateButton;
            CancelButton = cancelButton;
            Controls.Add(layout);

            Shown += (_, _) => _companyNameTextBox.Focus();
        }

        public string? EnteredCompanyName => NullIfWhiteSpace(_companyNameTextBox.Text);

        public string? EnteredHiringManagerName => NullIfWhiteSpace(_hiringManagerTextBox.Text);

        public string? EnteredPositionTitle => NullIfWhiteSpace(_positionTitleTextBox.Text);

        private static Label NewFieldLabel(string text) => new()
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold),
            Text = text
        };

        private static string? NullIfWhiteSpace(string value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
