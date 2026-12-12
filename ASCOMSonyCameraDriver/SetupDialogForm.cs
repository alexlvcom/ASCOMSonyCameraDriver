using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ASCOM.Utilities;
using ASCOM.SonyMirrorless;
using System.Collections;

namespace ASCOM.SonyMirrorless
{
    [ComVisible(false)]					// Form not registered for COM!
    public partial class SetupDialogForm : Form
    {
        internal bool InInit = false;
        internal Camera ascomCamera;
        private readonly CheckBox automaticCameraName = new CheckBox();
        private readonly TextBox customCameraName = new TextBox();
        private readonly Button refreshCameras = new Button();
        private readonly Label cameraScanStatus = new Label();

        private readonly ComboBox dialogTheme = new ComboBox();
        private readonly TabPage lensFocusTab = new TabPage("Lens Focus");
        private readonly CheckBox checkBoxUsingCameraLens = new CheckBox();
        private readonly ComboBox comboBoxLenses = new ComboBox();
        private readonly CheckBox checkBoxHandsOffFocus = new CheckBox();

        private void AddLensFocusTab()
        {
            tabControl1.TabPages.Add(lensFocusTab);
            checkBoxUsingCameraLens.Text = "Enable Sony lens focuser";
            checkBoxUsingCameraLens.AutoSize = true;
            checkBoxUsingCameraLens.Location = new Point(20, 24);
            checkBoxUsingCameraLens.CheckedChanged += checkBoxUsingCameraLens_CheckedChanged;
            var lensLabel = new Label { Text = "Lens profile", AutoSize = true, Location = new Point(20, 64) };
            comboBoxLenses.DropDownStyle = ComboBoxStyle.DropDownList;
            comboBoxLenses.AccessibleName = "Lens profile";
            comboBoxLenses.SelectedIndexChanged += (_, __) => UpdateHandsOffFocus();
            comboBoxLenses.Location = new Point(160, 58);
            comboBoxLenses.Width = 490;
            checkBoxHandsOffFocus.Text = "Assume the focus ring stays untouched";
            checkBoxHandsOffFocus.AutoSize = true;
            checkBoxHandsOffFocus.Location = new Point(160, 94);
            var focusTools = new Button { Text = "Focus Tools", AutoSize = true, Location = new Point(160, 128) };
            focusTools.Click += ShowFocusTools;
            var help = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(640, 0),
                Location = new Point(20, 172),
                Text = "Set the lens switch to AF and the camera to MF. Connect the Sony camera first.\r\n" +
                    "For near-infinity profiles, pre-focus on a star before connecting the focuser.\r\n" +
                    "Focus Tools can send manual steps before the focuser connects."
            };
            lensFocusTab.Controls.AddRange(new Control[] { checkBoxUsingCameraLens, lensLabel, comboBoxLenses,
                checkBoxHandsOffFocus, focusTools, help });
        }

        private sealed class DialogOwner : IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public DialogOwner(IntPtr handle) { Handle = handle; }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);

        internal static IWin32Window FindOwner()
        {
            using (Process process = Process.GetCurrentProcess())
            {
                IntPtr window = GetForegroundWindow();
                uint processId;
                GetWindowThreadProcessId(window, out processId);
                // Never attach setup to an unrelated application that happens
                // to be active. Keep ownership within the ASCOM client process.
                if (processId != (uint)process.Id)
                    window = process.MainWindowHandle;
                if (window != IntPtr.Zero)
                    window = GetAncestor(window, 2); // GA_ROOT: top-level caller
                if (window == IntPtr.Zero || !IsWindowVisible(window))
                    return null;
                DiagnosticLog.Write("SetupDialog owner=" + window.ToInt64());
                return new DialogOwner(window);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BringToFront();
            Activate();
            DiagnosticLog.Write("SetupDialog shown handle=" + Handle.ToInt64());
            if (ascomCamera != null) BeginCameraScan();
        }

        public SetupDialogForm(Camera ascomCamera)
        {
            InitializeComponent();
            AddLensFocusTab();

            this.ascomCamera = ascomCamera;

            automaticCameraName.CheckedChanged += delegate { customCameraName.Visible = !automaticCameraName.Checked; };
            comboBoxCamera.SelectionChangeCommitted += delegate { LoadCameraName(); };
            refreshCameras.Click += delegate { BeginCameraScan(); };
            LoadCameraName();

            DriverCommon.ReadProfile();
            // Initialise current values of user settings from the ASCOM Profile
            InitUI();
            if (ascomCamera == null)
            {
                foreach (TabPage tab in new List<TabPage> { selectCameraTab, cameraPersonalityTab, driverSettingsTab, extrasTab })
                    tabControl1.TabPages.Remove(tab);
            }
            var jpegHelp = new Label();
            jpegHelp.AutoSize = false;
            jpegHelp.Location = new Point(16, 170);
            jpegHelp.Size = new Size(cameraPersonalityTab.ClientSize.Width - 32, 110);
            jpegHelp.Text = "In N.I.N.A.: select JPEG / HEIF for snapshots and RAW for sequences.\r\nThe driver switches the camera format and restores it after download.\r\nUse JPEG or HEIF size L. Preview pixels are scaled to the RAW numeric range.";
            cameraPersonalityTab.Controls.Add(jpegHelp);
            var appearance = new TabPage("Appearance");
            var themeLabel = new Label { Text = "Theme", AutoSize = true, Location = new Point(20, 24) };
            dialogTheme.DropDownStyle = ComboBoxStyle.DropDownList;
            dialogTheme.AccessibleName = themeLabel.Text;
            dialogTheme.Location = new Point(160, 20);
            dialogTheme.Width = 220;
            dialogTheme.Items.AddRange(new[] { "System", "Light", "Dark" });
            dialogTheme.SelectedIndex = Math.Max(0, dialogTheme.Items.IndexOf(DialogInteraction.LoadTheme()));
            appearance.Controls.AddRange(new Control[] { themeLabel, dialogTheme });
            tabControl1.TabPages.Add(appearance);
            var applyTheme = DialogInteraction.Apply(this);
            dialogTheme.SelectedIndexChanged += delegate { applyTheme((string)dialogTheme.SelectedItem); };
        }

        private void cmdOK_Click(object sender, EventArgs e) // OK button event handler
        {
            if (ascomCamera == null)
            {
                PersistSettings();
                return;
            }
            if (Camera.camera != null && Camera.camera.Connected && (short)comboBoxOutputFormat.SelectedValue != Camera.defaultReadoutMode)
            {
                MessageBox.Show("Disconnect the camera before changing the image output format.", "Sony Mirrorless");
                DialogResult = DialogResult.None;
                return;
            }
            string selectedCamera = comboBoxCamera.SelectedItem as string;
            if (selectedCamera != null)
            {
                string customName = customCameraName.Text.Trim();
                if (!automaticCameraName.Checked && (customName.Length == 0
                    || customName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || customName.EndsWith(".", StringComparison.Ordinal)))
                {
                    MessageBox.Show(this, "Enter a camera name that can be used in a filename.", "Sony Mirrorless");
                    DialogResult = DialogResult.None;
                    customCameraName.Focus();
                    return;
                }
                Camera.cameraNameOverride = automaticCameraName.Checked ? "" : customName;
                Camera.deviceId = selectedCamera;
            }
            if (Camera.tl != null) Camera.tl.Enabled = chkTrace.Checked;
            Camera.defaultReadoutMode = (short)comboBoxOutputFormat.SelectedValue;
            Camera.SaveRawImageData = checkBoxEnableSaveLocation.Checked;
            Camera.SaveRawImageFolder = textBoxSaveLocation.Text;
            Camera.SaveRawImageFolderWithDate = checkBoxAppendDate.Checked;
            Camera.SaveRawImageCreateMultipleDirectories = checkBoxCreateMultipleDirectories.Checked;
            Camera.UseLiveview = checkBoxUseLiveview.Checked;
            Camera.AutoLiveview = checkBoxAutoLiveview.Checked;
            Camera.Personality = (int)comboBoxPersonality.SelectedValue;
            Camera.BulbModeEnable = checkBoxBulbMode.Checked;
            Camera.BulbModeTime = short.Parse(textBoxBulbMode.Text.Trim());
            Camera.AllowISOAdjust = checkBoxAllowISOAdjust.Checked;
            PersistSettings();
        }

        internal void PersistSettings()
        {
            DialogInteraction.SaveTheme((string)dialogTheme.SelectedItem ?? "System");
            DriverCommon.Settings.UsingCameraLens = checkBoxUsingCameraLens.Checked;
            DriverCommon.Settings.LensId = ((Lens)comboBoxLenses.SelectedItem)?.Id ?? "";
            DriverCommon.Settings.HandsOffFocus = checkBoxHandsOffFocus.Checked;
            DriverCommon.WriteProfile();
        }

        private void cmdCancel_Click(object sender, EventArgs e) // Cancel button event handler
        {
            Close();
        }

        private void BrowseToAscom(object sender, EventArgs e) // Click on ASCOM logo event handler
        {
            try
            {
                System.Diagnostics.Process.Start("http://ascom-standards.org/");
            }
            catch (System.ComponentModel.Win32Exception noBrowser)
            {
                if (noBrowser.ErrorCode == -2147467259)
                    MessageBox.Show(noBrowser.Message);
            }
            catch (System.Exception other)
            {
                MessageBox.Show(other.Message);
            }
        }

        private void LoadCameraName()
        {
            string selected = comboBoxCamera.SelectedItem as string;
            string name = selected != null && selected == Camera.deviceId ? Camera.cameraNameOverride : "";
            automaticCameraName.Enabled = selected != null;
            automaticCameraName.Checked = String.IsNullOrEmpty(name);
            customCameraName.Text = name ?? "";
            customCameraName.Visible = !automaticCameraName.Checked;
        }

        private void BeginCameraScan()
        {
            if (!refreshCameras.Enabled) return;
            refreshCameras.Enabled = false;
            comboBoxCamera.Enabled = false;
            cmdOK.Enabled = false;
            cameraScanStatus.Text = "Checking connected cameras...";
            string selected = comboBoxCamera.SelectedItem as string;
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs args)
            {
                var timer = Stopwatch.StartNew();
                using (new Camera.SerializedAccess(ascomCamera, "Setup camera discovery"))
                {
                    if (Camera.camera != null && Camera.camera.Connected)
                    {
                        var connected = new ArrayList();
                        if (SonyCommon.IsPortableDevicePresent(Camera.camera.Info.DeviceName) != 0)
                            connected.Add(Camera.camera);
                        args.Result = connected;
                    }
                    else
                        args.Result = new SonyCameraEnumerator().Cameras;
                }
                DiagnosticLog.Write("Setup camera discovery elapsedMs=" + timer.ElapsedMilliseconds);
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs args)
            {
                worker.Dispose();
                if (IsDisposed || Disposing) return;
                comboBoxCamera.Items.Clear();
                if (args.Error != null)
                {
                    DiagnosticLog.Write("Setup camera discovery failed: " + args.Error);
                    LoadCameraName();
                    cameraScanStatus.Text = "Camera search failed.";
                }
                else
                {
                    foreach (SonyCamera candidate in (ArrayList)args.Result)
                        comboBoxCamera.Items.Add(candidate.DisplayName);

                    int connectedCount = comboBoxCamera.Items.Count;
                    comboBoxCamera.Enabled = connectedCount > 0;
                    string preferred = selected ?? Camera.deviceId;
                    if (preferred != null && comboBoxCamera.Items.Contains(preferred))
                        comboBoxCamera.SelectedItem = preferred;
                    else if (connectedCount == 1)
                        comboBoxCamera.SelectedIndex = 0;

                    if (!Equals(comboBoxCamera.SelectedItem, selected))
                        LoadCameraName();

                    cameraScanStatus.Text = connectedCount == 0 ? "No connected Sony camera found."
                        : connectedCount == 1 ? "1 Sony camera found." : connectedCount + " Sony cameras found.";
                }
                cmdOK.Enabled = true;
                refreshCameras.Enabled = true;
            };
            worker.RunWorkerAsync();
        }

        private void InitUI()
        {
            InInit = true;
            checkBoxUsingCameraLens.Checked = DriverCommon.Settings.UsingCameraLens;
            comboBoxLenses.Enabled = DriverCommon.Settings.UsingCameraLens;
            LensEnumerator lensEnumerator = new LensEnumerator();

            foreach (Lens lens in lensEnumerator.Lenses)
            {
                int id = comboBoxLenses.Items.Add(lens);

                if (lens.Id == DriverCommon.Settings.LensId)
                {
                    comboBoxLenses.SelectedIndex = id;
                }
            }

            checkBoxHandsOffFocus.Checked = DriverCommon.Settings.HandsOffFocus;
            UpdateHandsOffFocus();

            chkTrace.Checked = Camera.tl != null && Camera.tl.Enabled;
            checkBoxEnableSaveLocation.Checked = Camera.SaveRawImageData;
            textBoxSaveLocation.Enabled = Camera.SaveRawImageData;
            textBoxSaveLocation.Text = Camera.SaveRawImageFolder;
            checkBoxAppendDate.Enabled = textBoxSaveLocation.Enabled;
            checkBoxAppendDate.Checked = Camera.SaveRawImageFolderWithDate;
            checkBoxCreateMultipleDirectories.Enabled = textBoxSaveLocation.Enabled;
            checkBoxCreateMultipleDirectories.Checked = Camera.SaveRawImageCreateMultipleDirectories;

            buttonSelectFolder.Enabled = Camera.SaveRawImageData;
            checkBoxUseLiveview.Checked = Camera.UseLiveview;
            checkBoxAutoLiveview.Checked = Camera.AutoLiveview;

            Dictionary<int, string> personalities = new Dictionary<int, string>();

            personalities.Add(SonyCommon.PERSONALITY_APT, "APT");
            personalities.Add(SonyCommon.PERSONALITY_NINA, "N.I.N.A");
            personalities.Add(SonyCommon.PERSONALITY_SHARPCAP, "SharpCap");

            comboBoxPersonality.DataSource = new BindingSource(personalities, null);
            comboBoxPersonality.DisplayMember = "Value";
            comboBoxPersonality.ValueMember = "Key";

            comboBoxPersonality.SelectedValue = Camera.Personality;

            checkBoxBulbMode.Checked = Camera.BulbModeEnable;
            textBoxBulbMode.Text = Camera.BulbModeTime.ToString();
            textBoxBulbMode.Enabled = checkBoxBulbMode.Checked;

            checkBoxAllowISOAdjust.Checked = Camera.AllowISOAdjust;

            PopulateOutputFormats();

            comboBoxOutputFormat.SelectedValue = Camera.defaultReadoutMode;

            System.Reflection.Assembly assembly = System.Reflection.Assembly.GetExecutingAssembly();
            FileVersionInfo fileVersion = FileVersionInfo.GetVersionInfo(assembly.Location);

            textBoxVersion.Text = fileVersion.FileVersion;

            InInit = false;
//            timer1.Tick += showCameraStatus;
        }

/*        private void showCameraStatus(Object o, EventArgs eventArgs)
        {
            SonyCamera camera = Camera.camera;

            if (camera != null)
            {
                textBoxCameraConnected.Text = camera.Connected ? "Connected" : "Disconnected";

                if (camera.Connected)
                {
                    using (new Camera.SerializedAccess(ascomCamera, "setupDialog"))
                    {
                        Camera.LogMessage("setup", "Refresh Properties");
                        camera.RefreshProperties();
                        Camera.LogMessage("setup", "500e");
                        textBoxCameraMode.Text = camera.GetPropertyValue(0x500e).Text;
                        textBoxCameraCompressionMode.Text = camera.GetPropertyValue(0x5004).Text;
                        textBoxCameraExposureTime.Text = camera.GetPropertyValue(0xd20d).Text;
                        textBoxCameraISO.Text = camera.GetPropertyValue(0xd21e).Text;
                        textBoxCameraBatteryLevel.Text = camera.GetPropertyValue(0xd218).Text;
                        modeWarning.Visible = textBoxCameraMode.Text != "M";
                        Camera.LogMessage("setup", "All Props updated");
                    }
                }
                else
                {
                    textBoxCameraMode.Text = "-";
                    textBoxCameraCompressionMode.Text = "-";
                    textBoxCameraExposureTime.Text = "-";
                    textBoxCameraISO.Text = "-";
                    textBoxCameraBatteryLevel.Text = "-";
                    modeWarning.Visible = false;
                }
            }
            else
            {
                textBoxCameraConnected.Text = "Not Initialized";
            }
        }*/

        private void checkBoxEnableSaveLocation_CheckedChanged(object sender, EventArgs e)
        {
            textBoxSaveLocation.Enabled = ((CheckBox)sender).Checked;
            buttonSelectFolder.Enabled = ((CheckBox)sender).Checked;
            checkBoxAppendDate.Enabled = ((CheckBox)sender).Checked;
            checkBoxCreateMultipleDirectories.Enabled = ((CheckBox)sender).Checked;
        }

        private void selectFolder_Click(object sender, EventArgs e)
        {
            selectFolderDialog.SelectedPath = textBoxSaveLocation.Text;

            if (selectFolderDialog.ShowDialog() == DialogResult.OK)
            {
                textBoxSaveLocation.Text = selectFolderDialog.SelectedPath;
            }
        }

        private void comboBoxPersonality_SelectedIndexChanged(object sender, EventArgs e)
        {
            int personality = (int)comboBoxPersonality.SelectedValue;

            short currentOutputFormat = comboBoxOutputFormat.SelectedValue != null ? (short)comboBoxOutputFormat.SelectedValue : SonyCommon.OUTPUTFORMAT_RGGB;

            switch (personality)
            {
                case SonyCommon.PERSONALITY_APT:
                    // APT allows image output to be selected (though BGR will give interesting results)
                    // APT also supports RGB output so liveview can be enabled
                    comboBoxOutputFormat.Enabled = true;
                    checkBoxUseLiveview.Enabled = true;

                    PopulateOutputFormats();

                    comboBoxOutputFormat.SelectedValue = currentOutputFormat > 0 ? currentOutputFormat : SonyCommon.OUTPUTFORMAT_RGGB;
                    break;

                case SonyCommon.PERSONALITY_NINA:
                    // NINA selects RAW/JPEG readout per capture; this is the initial default.
                    PopulateOutputFormats();
                    comboBoxOutputFormat.SelectedValue = currentOutputFormat == SonyCommon.OUTPUTFORMAT_JPEG ? SonyCommon.OUTPUTFORMAT_JPEG : SonyCommon.OUTPUTFORMAT_RGGB;
                    comboBoxOutputFormat.Enabled = true;
                    checkBoxUseLiveview.Enabled = false;
                    checkBoxUseLiveview.Checked = false;
                    break;

                case SonyCommon.PERSONALITY_SHARPCAP:
                    // Sharpcap supports format specification, but wants BGR, not RGB
                    // Doesn't support Liveview selection
                    comboBoxOutputFormat.Enabled = true;

                    PopulateOutputFormats();

                    if (currentOutputFormat == SonyCommon.OUTPUTFORMAT_RGB)
                    {
                        currentOutputFormat = SonyCommon.OUTPUTFORMAT_BGR;
                    }

                    comboBoxOutputFormat.SelectedValue = currentOutputFormat;
                    checkBoxUseLiveview.Enabled = false;
                    checkBoxUseLiveview.Checked = false;
                    break;
            }
        }

        private void PopulateOutputFormats()
        {
            Dictionary<short, string> outputFormats = new Dictionary<short, string>();

            outputFormats.Add(SonyCommon.OUTPUTFORMAT_RGGB, "RAW/RGGB (Unprocessed)");
            outputFormats.Add(SonyCommon.OUTPUTFORMAT_JPEG, "JPEG / HEIF Preview (Full size, Mono)");

            switch ((int)comboBoxPersonality.SelectedValue)
            {
                case SonyCommon.PERSONALITY_APT:
                    outputFormats.Add(SonyCommon.OUTPUTFORMAT_RGB, "RGB (Processed)");
                    break;

                case SonyCommon.PERSONALITY_NINA:
                    break;

                case SonyCommon.PERSONALITY_SHARPCAP:
                    outputFormats.Add(SonyCommon.OUTPUTFORMAT_BGR, "BGR (Processed)");
                    break;
            }

            comboBoxOutputFormat.DataSource = new BindingSource(outputFormats, null);
            comboBoxOutputFormat.DisplayMember = "Value";
            comboBoxOutputFormat.ValueMember = "Key";
        }

        private void checkBoxAutoLiveview_CheckedChanged(object sender, EventArgs e)
        {
            if (!InInit && checkBoxAutoLiveview.Checked)
            {
                MessageBox.Show("Please note that this feature is experimental.\n\nThis will automatically take a LiveView image instead of a normal exposure if:\n  - The camera supports it\n  - The exposure time is set to less than\n    or equal to 0.00001s (in APT this is\n    represented as 0.000)");
            }
        }

        private void textBoxBulbMode_Validating(object sender, CancelEventArgs e)
        {
            // Lowest possible value is 1, highest is 30
            int value = -1;

            try
            {
                value = short.Parse(textBoxBulbMode.Text.Trim());
            }
            catch
            {
                // Value already invalid
            }

            if (value < 1 || value > 30)
            {
                e.Cancel = true;
                MessageBox.Show("Value for Bulb Mode must be a number from 1 to 30");
            }
        }

        private void checkBoxBulbMode_CheckedChanged(object sender, EventArgs e)
        {
            if (!InInit)
            {
                textBoxBulbMode.Enabled = checkBoxBulbMode.Checked;
                MessageBox.Show("Note that this option will only take effect if your camera's list of supported Exposure times is known.  See the wiki page at the bottom of the settings page for more info.");
            }
        }

        private void checkBoxAllowISOAdjust_CheckedChanged(object sender, EventArgs e)
        {
            if (!InInit)
            {
                MessageBox.Show("Note that this option will only take effect if your camera's list of supported ISO values is known.  See the wiki page at the bottom of the settings page for more info.");
            }
        }

        private void linkWiki_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                // Change the color of the link text by setting LinkVisited
                // to true.
                linkExposureAndISO.LinkVisited = true;

                //Call the Process.Start method to open the default browser
                //with a URL:
                System.Diagnostics.Process.Start("https://github.com/dougforpres/ASCOMSonyCameraDriver/wiki/Controlling-the-Exposure-Time-and-ISO-(Gain)");
            }
            catch (Exception)
            {
                MessageBox.Show("Unable to open link that was clicked.");
            }
        }

        private void linkLabel1_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                // Change the color of the link text by setting LinkVisited
                // to true.
                linkWiki.LinkVisited = true;

                //Call the Process.Start method to open the default browser
                //with a URL:
                System.Diagnostics.Process.Start("https://github.com/dougforpres/ASCOMSonyCameraDriver/wiki/");
            }
            catch (Exception)
            {
                MessageBox.Show("Unable to open link that was clicked.");
            }
        }

        private void checkBoxUsingCameraLens_CheckedChanged(object sender, EventArgs e)
        {
            comboBoxLenses.Enabled = checkBoxUsingCameraLens.Checked;
            UpdateHandsOffFocus();
        }

        private void UpdateHandsOffFocus()
        {
            var lens = (Lens)comboBoxLenses.SelectedItem;
            checkBoxHandsOffFocus.Enabled = checkBoxUsingCameraLens.Checked &&
                lens != null && !DriverCommon.IsNearInfinityLens(lens.Id);
        }

        private void ShowFocusTools(object sender, EventArgs e)
        {
            using (var tools = new FocusTools())
                tools.ShowDialog(this);
        }
    }
}
