using NewAI_CV_builder.Services;
using NewAI_CV_builder.Utilities;
using Serilog;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NewAI_CV_builder
{
    public partial class Form1 : Form
    {
        private const string DefaultOpenAiModel = "gpt-5.4-mini-2026-03-17";
        private const string DefaultClaudeModel = "claude-sonnet-5-5";
        private const string DefaultCoverLetterFileName = "CoverLetter.pdf";
        private const string DefaultCandidateFullName = "Olabamiji Oyetubo";
        private readonly string? developerLoomUrl = Environment.GetEnvironmentVariable("DEVELOPER_LOOM_URL");
        private readonly string? technicalWriterLoomUrl = Environment.GetEnvironmentVariable("TECHNICAL_WRITER_LOOM_URL");
        private readonly string? aiDeveloperLoomUrl = Environment.GetEnvironmentVariable("AI_DEVELOPER_LOOM_URL");
        private readonly string? genericLoomUrl = Environment.GetEnvironmentVariable("GENERIC_LOOM_URL");
        private readonly string? modakWebPic = Environment.GetEnvironmentVariable("MODAK_WEB_PIC");
        private readonly string? modakWebDesc = Environment.GetEnvironmentVariable("MODAK_WEB_DESC");
        private readonly string? helpMeRadBridgePic = Environment.GetEnvironmentVariable("HELP_ME_RAD_BRIDGE_PIC");
        private readonly string? helpMeRadBridgeDesc = Environment.GetEnvironmentVariable("HELP_ME_RAD_BRIDGE_DESC");
        private readonly string? jobSearchBuilderPic = Environment.GetEnvironmentVariable("JOB_SEARCH_BUILDER_PIC");
        private readonly string? jobSearchBuilderDesc = Environment.GetEnvironmentVariable("JOB_SEARCH_BUILDER_DESC");
        private readonly System.Windows.Forms.Timer _debounceTimer = new System.Windows.Forms.Timer();
        private bool _isUpdating;
        private readonly List<string> _jobTitles;

        // Not saved anywhere, so every launch starts on the default blue.
        private Color _accentColor = ResumeAccentColor.ToColor(ResumeAccentColor.DefaultHex);

        // Kept separate so stopping the resume flow never touches an in-flight
        // Upwork proposal, and vice versa. Both are only ever touched on the UI thread.
        private CancellationTokenSource? _resumeCancellationTokenSource;
        private CancellationTokenSource? _proposalCancellationTokenSource;
        private string? _lastCoverLetterCompanyName;
        private string? _lastCoverLetterHiringManagerName;
        private string? _lastCoverLetterPositionTitle;
        private string? _lastCoverLetterJobDescription;
        private JsbBridgeServer? _jsbBridgeServer;

        // Set while the resume box holds a job from JobSearchBuilder, so its CV is saved in a
        // per-job subfolder of RESUME_DOWNLOAD_PATH. Cleared when the resume box is emptied.
        private string? _jsbJobFolderName;

        public Form1()
        {
            InitializeComponent();
            _jobTitles = new List<string> { "-- Select a job title --", "Web Developer", "Desktop Developer", "Technical Writer", "AI Developer", "Other" };

            MoreRulesBox.DisplayMember = nameof(CheckBoxRuleItem.Text);
            MoreRulesBox.ValueMember = nameof(CheckBoxRuleItem.Value);
            MoreRulesBox.DataSource = CheckBoxRuleCatalog.JobTypeRules;

            Jobs_List.DataSource = _jobTitles;
            Jobs_List.SelectedIndex = 0;
            _debounceTimer.Interval = 300; // ms
            _debounceTimer.Tick += DebounceTimer_Tick;
            TextInput.TextChanged += TextInput_TextChanged;

            UpdateAccentChip();
        }
        private static readonly HttpClient _httpClaude = new HttpClient
        {
            BaseAddress = new Uri("https://api.anthropic.com/"),
            Timeout = TimeSpan.FromMinutes(5)
        };

        private static readonly HttpClient _httpOpenAI = new HttpClient
        {
            BaseAddress = new Uri("https://api.openai.com/")
        };

        private void DebounceTimer_Tick(object? sender, EventArgs e)
        {
            _debounceTimer.Stop();

            if (_isUpdating) return;

            if (IsAiError(TextOutput.Text))
            {
                JsonCV.Text = string.Empty;
            }
            else
            {
                _isUpdating = true;
                JsonCV.Text = MarkdownText.StripCodeFence(TextOutput.Text);
                _isUpdating = false;

                Generate_Rsme.PerformClick();
            }

            UpdateClearButtons();
        }

        public static async Task<string> CallOpenAiAsync(string prompt, string apiKey, CancellationToken cancellationToken = default)
        {
            var model = ResolveModel("OPENAI_MODEL", DefaultOpenAiModel);
            Log.Information("CallOpenAiAsync started. Model={Model} PromptLength={PromptLength}", model, prompt?.Length ?? 0);

            var preview = (prompt ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            if (preview.Length > 200)
                preview = preview.Substring(0, 200) + "...";
            Log.Debug("Prompt preview: {PromptPreview}", preview);

            var request = new
            {
                model,
                input = prompt,
                reasoning = new
                {
                    effort = "none"
                }
            };

            using var msg = new HttpRequestMessage(HttpMethod.Post, "v1/responses");
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            var payload = JsonSerializer.Serialize(request);
            msg.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            Log.Debug("Sending HTTP request to OpenAI Responses API. PayloadSize={PayloadSizeBytes}", payload?.Length ?? 0);

            try
            {
                using var resp = await _httpOpenAI.SendAsync(msg, cancellationToken).ConfigureAwait(false);
                var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

                Log.Debug("HTTP response received. StatusCode={StatusCode}, ResponseSize={ResponseSizeBytes}", resp.StatusCode, json?.Length ?? 0);

                if (!resp.IsSuccessStatusCode)
                {
                    Log.Error("OpenAI API returned non-success status. StatusCode={StatusCode} Reason={ReasonPhrase}", (int)resp.StatusCode, resp.ReasonPhrase);
                    Log.Debug("OpenAI error body: {ResponseBody}", json);
                    return $"Error: {(int)resp.StatusCode} {resp.ReasonPhrase}\n{json}";
                }

                var result = AiResponseParser.ParseOpenAi(json ?? string.Empty);
                Log.Information("CallOpenAiAsync completed. Model={Model} IsError={IsError} OutputLength={OutputLength}",
                    model, IsAiError(result), result.Length);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // User pressed Stop — expected, not a failure. An HttpClient timeout also
                // surfaces as OperationCanceledException, so the token guard keeps the two apart.
                Log.Information("CallOpenAiAsync cancelled by the user.");
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Exception occurred while calling OpenAI API");
                throw;
            }
        }

        public static async Task<string> CallClaudeAsync(string prompt, string apiKey, CancellationToken cancellationToken = default)
        {
            var model = ResolveModel("CLAUDE_MODEL", DefaultClaudeModel);
            Log.Information("CallClaudeAsync started. Model={Model} PromptLength={PromptLength}", model, prompt?.Length ?? 0);
            var preview = (prompt ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
            if (preview.Length > 200)
                preview = preview.Substring(0, 200) + "...";
            Log.Debug("Prompt preview: {PromptPreview}", preview);

            var request = new
            {
                model,
                max_tokens = 16000,
                output_config = new
                {
                    effort = "low"
                },
                messages = new[]
                {
            new
            {
                role = "user",
                content = prompt
            }
        }
            };

            using var msg = new HttpRequestMessage(HttpMethod.Post, "v1/messages");
            msg.Headers.Add("x-api-key", apiKey);
            msg.Headers.Add("anthropic-version", "2023-06-01");

            var payload = JsonSerializer.Serialize(request);
            msg.Content = new StringContent(payload, Encoding.UTF8, "application/json");

            Log.Debug("Sending HTTP request to Claude API. PayloadSize={PayloadSizeBytes}", payload?.Length ?? 0);

            try
            {
                using var resp = await _httpClaude.SendAsync(msg, cancellationToken).ConfigureAwait(false);
                var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                Log.Debug("HTTP response received. StatusCode={StatusCode}, ResponseSize={ResponseSizeBytes}", resp.StatusCode, json?.Length ?? 0);

                if (!resp.IsSuccessStatusCode)
                {
                    Log.Error("Claude API returned non-success status. StatusCode={StatusCode} Reason={ReasonPhrase}", (int)resp.StatusCode, resp.ReasonPhrase);
                    Log.Debug("Claude error body: {ResponseBody}", json);
                    return $"Error: {(int)resp.StatusCode} {resp.ReasonPhrase}\n{json}";
                }

                var result = AiResponseParser.ParseClaude(json ?? string.Empty);
                Log.Information("CallClaudeAsync completed. Model={Model} IsError={IsError} OutputLength={OutputLength}",
                    model, IsAiError(result), result.Length);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // User pressed Stop — expected, not a failure. An HttpClient timeout also
                // surfaces as OperationCanceledException, so the token guard keeps the two apart.
                Log.Information("CallClaudeAsync cancelled by the user.");
                throw;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Exception occurred while calling Claude API");
                throw;
            }
        }
        private async void SendBtn_Click(object sender, EventArgs e)
        {
            //check if textbox is empty 
            if (string.IsNullOrWhiteSpace(TextInput.Text))
            {
                MessageBox.Show("Please enter a prompt before sending.", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (string.IsNullOrWhiteSpace(textBox1.Text) && !jsonResumeCheck.Checked)
            {
                MessageBox.Show("Please select a json resume before sending.", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!openAICheckBox.Checked && !claudeCheckBox.Checked)
            {
                MessageBox.Show("Please select an AI model (OpenAI or Claude).", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var useOpenAi = openAICheckBox.Checked;
            var apiKeySetting = ApiKeySettingFor(useOpenAi);

            // The base resume path only matters when the user asked for the base resume;
            // otherwise the path comes from textBox1, which is already validated above.
            var required = jsonResumeCheck.Checked
                ? new[] { apiKeySetting, "BASE_RESUME_FILE_NAME" }
                : new[] { apiKeySetting };

            if (!EnsureSettings(required))
                return;

            var apiKey = RequiredSettings.Get(apiKeySetting);

            _resumeCancellationTokenSource?.Dispose();
            _resumeCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _resumeCancellationTokenSource.Token;

            BeginResumeWork();
            TextOutput.Text = "Loading...";
            SetBusy(useOpenAi
                ? "Tailoring resume with OpenAI…"
                : "Tailoring resume with Claude…");

            try
            {
                var resumePath = jsonResumeCheck.Checked
                    ? RequiredSettings.Get("BASE_RESUME_FILE_NAME")
                    : textBox1.Text;

                var resumeJson = await File.ReadAllTextAsync(resumePath, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                var prompt = AtsResumePromptBuilder.Build(TextInput.Text, resumeJson);

                cancellationToken.ThrowIfCancellationRequested();
                var result = useOpenAi
                    ? await CallOpenAiAsync(prompt, apiKey, cancellationToken)
                    : await CallClaudeAsync(prompt, apiKey, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                RenderAiResult(result, TextOutput,
                    "Resume tailored — generating PDF…", "Resume tailoring failed");
            }
            catch (OperationCanceledException)
            {
                Log.Information("Resume tailoring stopped by the user.");
                DiscardResumeOutput();
                SetIdle("Resume generation stopped.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Resume tailoring failed");
                TextOutput.Text = string.Empty;
                SetIdle($"Resume tailoring failed: {ex.Message}", isError: true);
            }
            finally
            {
                EndResumeWork();
            }
        }

        /// <summary>
        /// Puts the resume half of the form into its running state: both start buttons off,
        /// the stop button showing in the colour button's place. Paired with
        /// <see cref="EndResumeWork"/> in a finally block.
        /// </summary>
        private void BeginResumeWork()
        {
            SendBtn.Enabled = false;
            Generate_Rsme.Enabled = false;
            AccentColorBtn.Visible = false;
            StopResumeBtn.Visible = true;
            StopResumeBtn.Enabled = true;
            UpdateClearButtons();
        }

        /// <summary>
        /// Restores the resume controls and releases the resume cancellation source, whichever
        /// way the flow ended.
        /// </summary>
        private void EndResumeWork()
        {
            _resumeCancellationTokenSource?.Dispose();
            _resumeCancellationTokenSource = null;

            StopResumeBtn.Enabled = false;
            StopResumeBtn.Visible = false;
            AccentColorBtn.Visible = true;
            SendBtn.Enabled = true;
            Generate_Rsme.Enabled = true;
            UpdateClearButtons();
        }

        private void ClearResumeBtn_Click(object? sender, EventArgs e)
        {
            if ((TextOutput.TextLength > 0 || JsonCV.TextLength > 0) &&
                MessageBox.Show(this, "Clear the job description and resume output?", "Clear Resume Fields",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            TextInput.Clear();
            DiscardResumeOutput();
            SetIdle("Resume fields cleared.");
            TextInput.Select();
        }

        /// <summary>
        /// Clears the tailoring output and cancels the debounce tick queued by the text change.
        /// </summary>
        private void DiscardResumeOutput()
        {
            TextOutput.Text = string.Empty;
            JsonCV.Text = string.Empty;
            _debounceTimer.Stop();
        }

        /// <summary>
        /// Renders a completed AI call into the output box and reflects success/failure in the
        /// status bar. Called on the UI thread after awaiting the API helper, so no marshalling
        /// is needed; re-enabling the triggering button is the caller's <c>finally</c> block.
        /// </summary>
        private void RenderAiResult(string result, TextBox output,
            string successStatus, string failureStatus, bool copyToClipboard = false)
        {
            output.Text = result;
            var failed = result.StartsWith("Error:");

            if (!failed && copyToClipboard && !string.IsNullOrEmpty(result))
            {
                try
                {
                    Clipboard.SetText(result);
                }
                catch (Exception ex)
                {
                    Log.Warning(ex, "Failed to copy AI output to clipboard");
                }
            }

            SetIdle(failed ? $"{failureStatus} — see the output box for details." : successStatus, isError: failed);
        }

        /// <summary>
        /// Guards a workflow behind the environment variables it needs, naming every missing one.
        /// Returns false when the caller should stop before doing any work; once it returns true,
        /// <see cref="RequiredSettings.Get"/> is safe for each of those names.
        /// </summary>
        private bool EnsureSettings(params string[] names)
        {
            var missing = RequiredSettings.FindMissing(names);

            if (missing.Count == 0)
                return true;

            Log.Warning("Action blocked — missing configuration: {MissingSettings}", string.Join(", ", missing));
            MessageBox.Show(this, RequiredSettings.DescribeMissing(missing),
                "Configuration Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);

            return false;
        }

        /// <summary>
        /// Names the API key setting for the model the user picked.
        /// </summary>
        private static string ApiKeySettingFor(bool useOpenAi) =>
            useOpenAi ? "OPENAI_API_KEY" : "CLAUDIUS_API_KEY";

        private static string ResolveModel(string settingName, string defaultModel)
        {
            var configuredModel = Environment.GetEnvironmentVariable(settingName);
            return string.IsNullOrWhiteSpace(configuredModel) ? defaultModel : configuredModel.Trim();
        }

        private static bool IsAiError(string? result) =>
            result?.StartsWith("Error:", StringComparison.Ordinal) == true;

        private void SetBusy(string message)
        {
            statusLabel.ForeColor = SystemColors.ControlText;
            statusLabel.Text = message;
            statusProgress.Visible = true;
        }

        private void SetIdle(string message, bool isError = false)
        {
            statusProgress.Visible = false;
            statusLabel.ForeColor = isError ? Color.Firebrick : SystemColors.ControlText;
            statusLabel.Text = message;
        }

        private void JsonCV_DoubleClick(object sender, EventArgs e)
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Select a JSON file";
                ofd.Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*";
                ofd.Multiselect = false;
                ofd.CheckFileExists = true;
                ofd.CheckPathExists = true;

                if (ofd.ShowDialog(this) != DialogResult.OK)
                    return;

                try
                {
                    // Read and render file contents
                    var json = File.ReadAllText(ofd.FileName, Encoding.UTF8);
                    JsonCV.Text = json;

                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Failed to load file:\n" + ex.Message,
                        "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async void Generate_Rsme_Click(object sender, EventArgs e)
        {
            // check if JsonCV is empty
            if (string.IsNullOrWhiteSpace(JsonCV.Text) && !_isUpdating)
            {
                MessageBox.Show("Please load a JSON CV before generating the resume.", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (JsonCV.Text == "Loading...") return;

            if (IsAiError(JsonCV.Text))
            {
                SetIdle("PDF generation blocked because the AI request failed.", isError: true);
                return;
            }

            // Checked before Path.Combine: a blank value there throws ArgumentNullException
            // outside the try below, which would take the whole app down from an async void handler.
            if (!EnsureSettings("RESUME_DOWNLOAD_PATH", "RESUME_FILE_NAME"))
                return;

            var downloadsFolder = ResolveResumeOutputPath();

            _resumeCancellationTokenSource?.Dispose();
            _resumeCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _resumeCancellationTokenSource.Token;

            BeginResumeWork();
            SetBusy("Generating PDF via resumake.io…");

            try
            {
                await ResumakePlaywrightFlow.GeneratePdfFromJsonAsync(new ResumePdfRequest
                {
                    ResumeJson = JsonCV.Text,
                    OutputPdfFilePath = downloadsFolder,
                    AccentColor = ResumeAccentColor.ToHex(_accentColor)
                }, cancellationToken);

                SetIdle($"PDF saved to {downloadsFolder}");
                MessageBox.Show(this, "Resume generated successfully",
                    "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Log.Information("Resume generated successfully at {OutputPath}", downloadsFolder);
            }
            catch (OperationCanceledException)
            {
                Log.Information("PDF generation stopped by the user.");
                SetIdle("PDF generation stopped.");
            }
            catch (Exception ex)
            {
                SetIdle("PDF generation failed: " + ex.Message, isError: true);
                MessageBox.Show(this, "Failed to generate resume:\n" + ex.Message,
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);

                Log.Error(ex, "Resume generation failed");
            }
            finally
            {
                EndResumeWork();
            }
        }

        private void AccentColorBtn_Click(object sender, EventArgs e)
        {
            accentColorMenu.Show(AccentColorBtn, new Point(0, AccentColorBtn.Height));
        }

        private void ChooseAccentColorItem_Click(object sender, EventArgs e)
        {
            accentColorDialog.Color = _accentColor;

            if (accentColorDialog.ShowDialog(this) != DialogResult.OK)
                return;

            var picked = accentColorDialog.Color;

            if (ResumeAccentColor.IsHardToReadOnWhite(ResumeAccentColor.ToHex(picked)))
            {
                var answer = MessageBox.Show(this,
                    "This colour is very light, so headers and links may be hard to read on a white page.\n\nUse it anyway?",
                    "Light Colour", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (answer != DialogResult.Yes)
                    return;
            }

            SetAccentColor(picked);
        }

        private void ResetAccentColorItem_Click(object sender, EventArgs e)
        {
            SetAccentColor(ResumeAccentColor.ToColor(ResumeAccentColor.DefaultHex));
        }

        private void SetAccentColor(Color color)
        {
            _accentColor = color;
            UpdateAccentChip();

            var hex = ResumeAccentColor.ToHex(color);
            Log.Information("CV accent colour set to {AccentColor}", hex);
            SetIdle(hex == ResumeAccentColor.DefaultHex
                ? "CV accent colour reset to the default blue."
                : $"CV accent colour set to {hex}.");
        }

        /// <summary>
        /// Redraws the small square on the colour button so it shows the current accent.
        /// </summary>
        private void UpdateAccentChip()
        {
            var chip = new Bitmap(14, 14);
            using (var graphics = Graphics.FromImage(chip))
            using (var fill = new SolidBrush(_accentColor))
            {
                graphics.FillRectangle(fill, 0, 0, 14, 14);
                graphics.DrawRectangle(Pens.Gray, 0, 0, 13, 13);
            }

            var previous = AccentColorBtn.Image;
            AccentColorBtn.Image = chip;
            previous?.Dispose();
        }

        private void StopResumeBtn_Click(object sender, EventArgs e)
        {
            // Disable first: the flow's finally block hides the button, but that only runs once
            // the cancellation has actually unwound, so this blocks repeat clicks meanwhile.
            StopResumeBtn.Enabled = false;
            Log.Information("Stop requested for the resume flow.");
            _resumeCancellationTokenSource?.Cancel();
        }

        private void StopProposalBtn_Click(object sender, EventArgs e)
        {
            StopProposalBtn.Enabled = false;
            Log.Information("Stop requested for the proposal or cover letter flow.");
            _proposalCancellationTokenSource?.Cancel();
        }

        private void TextOutput_TextChanged(object sender, EventArgs e)
        {
            _debounceTimer.Stop();

            if (IsAiError(TextOutput.Text))
                return;

            _debounceTimer.Start();
        }

        private void Jobs_List_SelectedIndexChanged(object sender, EventArgs e)
        {

        }

        private async void Upwk_btn_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(UptextInput.Text))
            {
                MessageBox.Show("Please enter a prompt before sending.", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (Jobs_List.SelectedIndex <= 0)
            {
                MessageBox.Show("Please select a job title.");
                return;
            }
            if (!openAICheckBox.Checked && !claudeCheckBox.Checked)
            {
                MessageBox.Show("Please select an AI model (OpenAI or Claude).", "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var useOpenAi = openAICheckBox.Checked;
            var apiKeySetting = ApiKeySettingFor(useOpenAi);

            if (!EnsureSettings(apiKeySetting))
                return;

            var apiKey = RequiredSettings.Get(apiKeySetting);

            _proposalCancellationTokenSource?.Dispose();
            _proposalCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _proposalCancellationTokenSource.Token;

            BeginProposalWork();
            UptextOutput.Text = "Loading...";
            SetBusy(useOpenAi
                ? "Generating proposal with OpenAI…"
                : "Generating proposal with Claude…");

            IEnumerable<string> runtimeRules = MoreRulesBox.CheckedItems.Cast<CheckBoxRuleItem>().Select(x => x.Value);

            var selectedJob = Jobs_List.SelectedValue?.ToString() ?? string.Empty;

            var loomUrl = selectedJob switch
            {
                "Technical Writer" => technicalWriterLoomUrl,
                "AI Developer" => aiDeveloperLoomUrl,
                "Other" => genericLoomUrl,
                _ => developerLoomUrl
            };

            var projectHighlights = GetProjectHighlights(selectedJob);

            try
            {
                string prompt = AtsResumePromptBuilder.BuildUpwork(new UpworkProposalRequest
                {
                    JobDescription = UptextInput.Text,
                    JobType = selectedJob,
                    LoomUrl = loomUrl,
                    RuntimeRules = runtimeRules,
                    ProjectHighlights = projectHighlights
                });

                cancellationToken.ThrowIfCancellationRequested();
                var result = useOpenAi
                    ? await CallOpenAiAsync(prompt, apiKey, cancellationToken)
                    : await CallClaudeAsync(prompt, apiKey, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                RenderAiResult(result, UptextOutput,
                    "Proposal generated and copied to your clipboard.", "Proposal generation failed",
                    copyToClipboard: true);
            }
            catch (OperationCanceledException)
            {
                Log.Information("Proposal generation stopped by the user.");

                // Clear only the placeholder — any proposal already in the box is the user's.
                if (UptextOutput.Text == "Loading...")
                    UptextOutput.Text = string.Empty;

                SetIdle("Proposal generation stopped.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Proposal generation failed");
                UptextOutput.Text = string.Empty;
                SetIdle($"Proposal generation failed: {ex.Message}", isError: true);
            }
            finally
            {
                EndProposalWork();
            }
        }

        private async void CoverLetterBtn_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(UptextInput.Text))
            {
                MessageBox.Show("Please enter a job description before generating a cover letter.",
                    "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (Jobs_List.SelectedIndex <= 0)
            {
                MessageBox.Show("Please select a job title.",
                    "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!openAICheckBox.Checked && !claudeCheckBox.Checked)
            {
                MessageBox.Show("Please select an AI model (OpenAI or Claude).",
                    "Input Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var jobDescription = UptextInput.Text;
            var extractedMetadata = JobDescriptionMetadataExtractor.Extract(jobDescription);
            var isSameJobDescription = string.Equals(
                jobDescription,
                _lastCoverLetterJobDescription,
                StringComparison.Ordinal);

            using var detailsDialog = new CoverLetterDetailsDialog(
                isSameJobDescription
                    ? _lastCoverLetterCompanyName ?? extractedMetadata.CompanyName
                    : extractedMetadata.CompanyName,
                isSameJobDescription ? _lastCoverLetterHiringManagerName : null,
                isSameJobDescription
                    ? _lastCoverLetterPositionTitle ?? extractedMetadata.PositionTitle
                    : extractedMetadata.PositionTitle);

            if (detailsDialog.ShowDialog(this) != DialogResult.OK)
                return;

            _lastCoverLetterCompanyName = detailsDialog.EnteredCompanyName;
            _lastCoverLetterHiringManagerName = detailsDialog.EnteredHiringManagerName;
            _lastCoverLetterPositionTitle = detailsDialog.EnteredPositionTitle;
            _lastCoverLetterJobDescription = jobDescription;

            var useOpenAi = openAICheckBox.Checked;
            var apiKeySetting = ApiKeySettingFor(useOpenAi);

            if (!EnsureSettings(apiKeySetting, "RESUME_DOWNLOAD_PATH"))
                return;

            var apiKey = RequiredSettings.Get(apiKeySetting);
            var selectedJob = Jobs_List.SelectedValue?.ToString() ?? string.Empty;
            var configuredFileName = Environment.GetEnvironmentVariable("COVER_LETTER_FILE_NAME");
            var configuredBaseName = string.IsNullOrWhiteSpace(configuredFileName)
                ? string.Empty
                : Path.GetFileName(configuredFileName.Trim());
            var coverLetterFileName = string.IsNullOrWhiteSpace(configuredBaseName)
                ? DefaultCoverLetterFileName
                : Path.ChangeExtension(configuredBaseName, ".pdf");
            var outputPath = Path.Combine(RequiredSettings.Get("RESUME_DOWNLOAD_PATH"), coverLetterFileName);

            _proposalCancellationTokenSource?.Dispose();
            _proposalCancellationTokenSource = new CancellationTokenSource();
            var cancellationToken = _proposalCancellationTokenSource.Token;

            BeginProposalWork();
            UptextOutput.Text = "Loading...";
            SetBusy(useOpenAi
                ? "Generating cover letter with OpenAI…"
                : "Generating cover letter with Claude…");

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var runtimeRules = MoreRulesBox.CheckedItems
                    .Cast<CheckBoxRuleItem>()
                    .Select(item => item.Value);
                var prompt = AtsResumePromptBuilder.BuildCoverLetter(new CoverLetterRequest
                {
                    JobDescription = UptextInput.Text,
                    JobType = selectedJob,
                    CandidateName = DefaultCandidateFullName,
                    CompanyName = _lastCoverLetterCompanyName,
                    HiringManagerName = _lastCoverLetterHiringManagerName,
                    PositionTitle = _lastCoverLetterPositionTitle,
                    RuntimeRules = runtimeRules,
                    ProjectHighlights = GetProjectHighlights(selectedJob)
                });

                var result = useOpenAi
                    ? await CallOpenAiAsync(prompt, apiKey, cancellationToken)
                    : await CallClaudeAsync(prompt, apiKey, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                if (IsAiError(result))
                {
                    RenderAiResult(result, UptextOutput,
                        "Cover letter generated.", "Cover letter generation failed");
                    return;
                }

                var coverLetter = AiResponseParser.ParseCoverLetter(result);

                await ResumakePlaywrightFlow.GenerateCoverLetterPdfAsync(new CoverLetterPdfRequest
                {
                    ResumeJson = "{}",
                    CoverLetter = coverLetter,
                    OutputPdfFilePath = outputPath,
                    AccentColor = ResumeAccentColor.ToHex(_accentColor)
                }, cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();
                RenderAiResult(coverLetter.ToPlainText(), UptextOutput,
                    $"Cover letter copied and saved to {outputPath}",
                    "Cover letter generation failed", copyToClipboard: true);

                Log.Information(
                    "Cover letter generated. JobType={JobType} Provider={Provider} OutputPath={OutputPath}",
                    selectedJob,
                    useOpenAi ? "OpenAI" : "Claude",
                    outputPath);

                MessageBox.Show(this, "Cover letter generated successfully.",
                    "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (OperationCanceledException)
            {
                Log.Information("Cover letter generation stopped by the user. JobType={JobType}", selectedJob);
                if (UptextOutput.Text == "Loading...")
                    UptextOutput.Text = string.Empty;
                SetIdle("Cover letter generation stopped.");
            }
            catch (FormatException ex)
            {
                Log.Warning(ex, "The AI returned invalid cover letter JSON. JobType={JobType}", selectedJob);
                UptextOutput.Text = "Error: " + ex.Message;
                SetIdle("Cover letter generation failed — the AI returned invalid JSON.", isError: true);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Cover letter generation failed. JobType={JobType} OutputPath={OutputPath}",
                    selectedJob, outputPath);
                UptextOutput.Text = string.Empty;
                SetIdle($"Cover letter generation failed: {ex.Message}", isError: true);
                MessageBox.Show(this, "Failed to generate cover letter:\n" + ex.Message,
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                EndProposalWork();
            }
        }

        private IEnumerable<ProjectHighlight>? GetProjectHighlights(string selectedJob) => selectedJob switch
        {
            "AI Developer" => new List<ProjectHighlight>
            {
                new() { Name = "Modak Web", PictureUrl = modakWebPic, Description = modakWebDesc },
                new() { Name = "Help Me Rad Bridge", PictureUrl = helpMeRadBridgePic, Description = helpMeRadBridgeDesc },
                new() { Name = "Job Search Builder", PictureUrl = jobSearchBuilderPic, Description = jobSearchBuilderDesc }
            },
            "Desktop Developer" => new List<ProjectHighlight>
            {
                new() { Name = "Job Search Builder", PictureUrl = jobSearchBuilderPic, Description = jobSearchBuilderDesc }
            },
            _ => null
        };

        private void BeginProposalWork()
        {
            Upwk_btn.Enabled = false;
            CoverLetterBtn.Enabled = false;
            StopProposalBtn.Visible = true;
            StopProposalBtn.Enabled = true;
            UpdateClearButtons();
        }

        private void EndProposalWork()
        {
            _proposalCancellationTokenSource?.Dispose();
            _proposalCancellationTokenSource = null;

            StopProposalBtn.Enabled = false;
            StopProposalBtn.Visible = false;
            Upwk_btn.Enabled = true;
            CoverLetterBtn.Enabled = true;
            UpdateClearButtons();
        }

        private void ClearProposalBtn_Click(object? sender, EventArgs e)
        {
            if (UptextOutput.TextLength > 0 &&
                MessageBox.Show(this, "Clear the job post and generated text?", "Clear Proposal and Cover Letter Fields",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            UptextInput.Clear();
            UptextOutput.Clear();
            SetIdle("Proposal and cover letter fields cleared.");
            UptextInput.Select();
        }

        private void UpdateClearButtons()
        {
            // Tailoring queues PDF generation through the debounce timer.
            var canClear = _resumeCancellationTokenSource is null &&
                _proposalCancellationTokenSource is null && !_debounceTimer.Enabled;
            ClearResumeBtn.Enabled = canClear;
            ClearProposalBtn.Enabled = canClear;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartJsbBridge();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _jsbBridgeServer?.Dispose();
            _jsbBridgeServer = null;
            base.OnFormClosed(e);
        }

        /// <summary>
        /// Starts the local JobSearchBuilder bridge when JSB_BRIDGE_ENABLED is set. Started from
        /// OnLoad so the window handle exists before any request can be marshalled to it.
        /// </summary>
        private void StartJsbBridge()
        {
            var result = JsbBridgeSettings.Load(Environment.GetEnvironmentVariable);

            if (result.Problem is not null)
            {
                Log.Warning("JobSearchBuilder bridge not started. Problem={Problem}", result.Problem);
                SetIdle("JobSearchBuilder link is off: " + result.Problem, isError: true);
                return;
            }

            if (result.Settings is null)
                return;

            var server = new JsbBridgeServer(result.Settings, HandleIncomingJobAsync);
            try
            {
                server.Start();
                _jsbBridgeServer = server;
                SetIdle($"Listening for jobs from JobSearchBuilder on port {result.Settings.Port}.");
            }
            catch (System.Net.HttpListenerException ex)
            {
                server.Dispose();
                Log.Error(ex, "JobSearchBuilder bridge could not start. Port={Port}", result.Settings.Port);
                SetIdle($"JobSearchBuilder link could not use port {result.Settings.Port}. " +
                    $"Is it already in use? Change {JsbBridgeSettings.PortSetting} in .env.", isError: true);
            }
        }

        /// <summary>
        /// Called by the bridge on a thread-pool thread. Moves to the UI thread and reports what
        /// the form did with the job.
        /// </summary>
        private Task<JsbJobResult> HandleIncomingJobAsync(JsbJobRequest job)
        {
            var completion = new TaskCompletionSource<JsbJobResult>(TaskCreationOptions.RunContinuationsAsynchronously);

            try
            {
                BeginInvoke(() =>
                {
                    try
                    {
                        completion.SetResult(ApplyIncomingJob(job));
                    }
                    catch (Exception ex)
                    {
                        completion.SetException(ex);
                    }
                });
            }
            catch (InvalidOperationException)
            {
                // The form is closing and its handle is gone.
                completion.SetResult(new JsbJobResult(JsbJobOutcome.Busy));
            }

            return completion.Task;
        }

        /// <summary>
        /// Puts an incoming job into the resume (CV PDF) job description box. A job from
        /// JobSearchBuilder is ALWAYS for CV PDF generation: the proposal and cover letter boxes
        /// and the cover letter details are never touched. Never replaces text the user typed
        /// without asking, and never interrupts a resume run or a queued PDF.
        /// </summary>
        private JsbJobResult ApplyIncomingJob(JsbJobRequest job)
        {
            // CanFocus is false while any modal dialog (including a message box) is open, which
            // also covers a second job arriving while the replace prompt below is showing.
            // A proposal in flight doesn't block: it never reads or writes the resume box.
            var isBusy = _resumeCancellationTokenSource is not null ||
                _debounceTimer.Enabled ||
                !CanFocus;
            if (isBusy)
                return new JsbJobResult(JsbJobOutcome.Busy);

            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Activate();

            var jobLabel = DescribeIncomingJob(job);
            if (!string.IsNullOrWhiteSpace(TextInput.Text))
            {
                var answer = MessageBox.Show(this,
                    $"JobSearchBuilder sent {jobLabel}.\n\n" +
                    "Replace the resume job description with it? The tailored CV output is kept.",
                    "Job from JobSearchBuilder",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);

                if (answer != DialogResult.Yes)
                    return new JsbJobResult(JsbJobOutcome.Declined);
            }

            TextInput.Text = job.ToJobDescriptionText();
            TextInput.Select();

            // Set after the text so TextInput_TextChanged can't clear it, whatever the new text is.
            _jsbJobFolderName = JobFolderName.Create(job.Title, job.Company) ??
                $"job-{DateTime.Now:yyyyMMdd-HHmmss}";

            var hasDownloadSettings = RequiredSettings.FindMissing("RESUME_DOWNLOAD_PATH", "RESUME_FILE_NAME").Count == 0;
            var cvPath = hasDownloadSettings ? ResolveResumeOutputPath() : null;

            SetIdle(job.JobDescription is null
                ? $"Received {jobLabel} from JobSearchBuilder without a description. Paste the job description to continue."
                : $"Received {jobLabel} from JobSearchBuilder. Click Tailor with AI; the CV goes in the \"{_jsbJobFolderName}\" folder.");

            return new JsbJobResult(JsbJobOutcome.Applied, cvPath);
        }

        /// <summary>
        /// Where the resume PDF is written: RESUME_DOWNLOAD_PATH\RESUME_FILE_NAME, or
        /// RESUME_DOWNLOAD_PATH\&lt;job folder&gt;\RESUME_FILE_NAME while the resume box holds a job
        /// from JobSearchBuilder. Callers check both settings exist first.
        /// </summary>
        private string ResolveResumeOutputPath()
        {
            var baseFolder = RequiredSettings.Get("RESUME_DOWNLOAD_PATH");
            var fileName = RequiredSettings.Get("RESUME_FILE_NAME");

            return _jsbJobFolderName is null
                ? Path.Combine(baseFolder, fileName)
                : Path.Combine(baseFolder, _jsbJobFolderName, fileName);
        }

        private void TextInput_TextChanged(object? sender, EventArgs e)
        {
            // An emptied resume box (Clear button or deleting the text) ends the JobSearchBuilder job.
            if (TextInput.TextLength == 0)
                _jsbJobFolderName = null;
        }

        private static string DescribeIncomingJob(JsbJobRequest job) => (job.Title, job.Company) switch
        {
            ({ } title, { } company) => $"\"{title}\" at {company}",
            ({ } title, null) => $"\"{title}\"",
            (null, { } company) => $"a job at {company}",
            _ => "a job"
        };

        private void textBox1_DoubleClick(object sender, EventArgs e)
        {
            try
            {
                // Prefer the designer OpenFileDialog if it exists, otherwise create a transient one.
                var dialog = openFileDialog1 ?? new OpenFileDialog();

                dialog.Title = "Select a file or link";
                dialog.Filter = "All files (*.*)|*.*";
                dialog.Multiselect = false;
                dialog.CheckFileExists = false;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                // Set the chosen path/link to the textbox
                textBox1.Text = dialog.FileName;
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to select file/link in textBox1 double-click");
                MessageBox.Show(this, "Failed to select file or link:\n" + ex.Message,
                    "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void claudeCheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if (claudeCheckBox.Checked)
            {
                openAICheckBox.Checked = false;
            }
        }

        private void openAICheckBox_CheckedChanged(object sender, EventArgs e)
        {
            if(openAICheckBox.Checked)
            {
                claudeCheckBox.Checked = false;
            }
        }
    }
}
