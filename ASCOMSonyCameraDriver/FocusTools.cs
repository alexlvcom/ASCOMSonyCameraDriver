using System;
using System.Windows.Forms;

namespace ASCOM.SonyMirrorless
{
    public partial class FocusTools : Form
    {
        public FocusTools()
        {
            InitializeComponent();

            InitUI();
            DialogInteraction.Apply(this);
        }

        private void InitUI()
        {
            bool cameraConnected = DriverCommon.CameraConnected;
            bool rawStepsAvailable = cameraConnected && DriverCommon.Camera.GetFocusLimit() == 0;
            usbStepSize.Enabled = buttonNear.Enabled = buttonFar.Enabled = rawStepsAvailable;
            focusStatus.Text = !cameraConnected ? "Connect the Sony camera first."
                : rawStepsAvailable ? "Watch the focus scale on the camera."
                : "Use Focuser Position and Set. To use USB steps again, disconnect the focuser and reconnect only the camera.";
            buttonNear.Click += (_, __) => MoveStep(-(int)usbStepSize.Value);
            buttonFar.Click += (_, __) => MoveStep((int)usbStepSize.Value);
            UpdateFocusPositionInfo();
        }

        private void MoveStep(int step)
        {
            try
            {
                using (new Camera.SerializedAccess(null, "Test focus step"))
                {
                    if (!DriverCommon.CameraConnected || DriverCommon.Camera.GetFocusLimit() != 0)
                        throw new ASCOM.InvalidOperationException("Connect the Sony camera without the focuser before testing raw steps.");
                    DriverCommon.Camera.StepFocus(step);
                }
                focusStatus.Text = "Camera accepted step " + step + ". Check the focus scale.";
            }
            catch (Exception ex)
            {
                focusStatus.Text = ex.Message;
            }
        }

        private void UpdateFocusPositionInfo()
        {
            using (new Camera.SerializedAccess(null, "Focus Tools"))
            {
                int limit = DriverCommon.CameraConnected ? DriverCommon.Camera.GetFocusLimit() : 0;
                labelFocusPosition.Enabled = editFocusPosition.Enabled = buttonSet.Enabled = limit > 0;
                if (limit <= 0) return;
                int position = DriverCommon.Camera.GetFocus();
                editFocusPosition.Maximum = limit;
                editFocusPosition.Value = position;
                focusPosition.Position = (double)position / limit;
            }
        }

        private void linkLabelFlatiron_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            try
            {
                VisitLink();
            }
            catch (Exception)
            {
                MessageBox.Show("Unable to open link that was clicked.");
            }
        }

        private void VisitLink()
        {
            // Change the color of the link text by setting LinkVisited
            // to true.
            linkLabelFlatiron.LinkVisited = true;
            //Call the Process.Start method to open the default browser
            //with a URL:
            System.Diagnostics.Process.Start("https://www.flaticon.com/authors/icongeek26");
        }

        private void buttonSet_Click(object sender, EventArgs e)
        {
            try
            {
                using (new Camera.SerializedAccess(null, "Focus Tools move"))
                {
                    if (!DriverCommon.CameraConnected)
                        throw new ASCOM.NotConnectedException("Connect the Sony camera first.");
                    DriverCommon.Camera.SetFocus((int)editFocusPosition.Value);
                }
                UpdateFocusPositionInfo();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Sony Lens Focus");
            }
        }
    }
}
