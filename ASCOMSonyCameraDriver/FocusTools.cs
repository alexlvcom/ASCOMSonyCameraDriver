using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace ASCOM.SonyMirrorless
{
    public partial class FocusTools : Form
    {
        public FocusTools()
        {
            InitializeComponent();

            InitUI();
        }

        private void InitUI()
        {
            buttonLearn.Visible = false;
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + 120);
            var label = new Label { Text = "USB step size", Location = new Point(12, 270), AutoSize = true };
            var stepSize = new NumericUpDown
            {
                Location = new Point(155, 267), Width = 75, Minimum = 1, Maximum = 7, Value = 1,
                AccessibleName = "USB step size"
            };
            var near = new Button { Text = "Near", Location = new Point(250, 262), AutoSize = true };
            var far = new Button { Text = "Far", Location = new Point(365, 262), AutoSize = true };
            var status = new Label
            {
                Text = DriverCommon.CameraConnected ? "Watch the focus scale on the camera." : "Connect the Sony camera first.",
                Location = new Point(12, 318), AutoSize = true
            };
            near.Enabled = far.Enabled = DriverCommon.CameraConnected && DriverCommon.Camera.GetFocusLimit() == 0;
            if (DriverCommon.CameraConnected && !near.Enabled)
                status.Text = "Reconnect the camera to test raw steps without a calibrated position.";
            near.Click += (_, __) => MoveStep(-(int)stepSize.Value, status);
            far.Click += (_, __) => MoveStep((int)stepSize.Value, status);
            Controls.AddRange(new Control[] { label, stepSize, near, far, status });
            UpdateFocusPositionInfo();
        }

        private void MoveStep(int step, Label status)
        {
            try
            {
                using (new Camera.SerializedAccess(null, "Test focus step"))
                {
                    if (!DriverCommon.CameraConnected || DriverCommon.Camera.GetFocusLimit() != 0)
                        throw new ASCOM.InvalidOperationException("Connect the Sony camera without the focuser before testing raw steps.");
                    DriverCommon.Camera.StepFocus(step);
                }
                status.Text = "Camera accepted step " + step + ". Check the focus scale.";
            }
            catch (Exception ex)
            {
                status.Text = ex.Message;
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
