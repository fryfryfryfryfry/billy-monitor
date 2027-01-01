using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Billy
{
    // Direct download only. No telemetry, deep links, account IDs or dynamic arguments.
    internal static class SupportPage
    {
#if STORE
        internal static readonly bool Offered = false;
#else
        internal static readonly bool Offered = true;
#endif
        internal const string Address = "https://200iqworks.com/billy-monitor/#support";
        internal const string Title = "Support " + MonitorForm.ProductTitle + "…";
        internal const string Notice = "Optional support goes to 200 IQ, LLC and buys no extra features.";
        internal const string Description = "Opens the support page in your browser. " + Notice;
        internal static ProcessStartInfo Destination()
        {
            return new ProcessStartInfo(Address) { UseShellExecute = true, Verb = "open" };
        }
        internal static void Open(IWin32Window owner)
        {
#if !STORE
            try
            {
                using (Process opened = Process.Start(Destination())) { }
                return;
            }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
            catch (System.Security.SecurityException) { }
            MessageBox.Show(owner, "Windows could not open your browser. You can visit\r\n" + Address,
                MonitorForm.ProductTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
#endif
        }
        internal static Control Footer(Action launch)
        {
            var bar = new FlowLayoutPanel {
                Dock = DockStyle.Bottom, FlowDirection = FlowDirection.TopDown, WrapContents = false,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0,10,0,0),
                TabIndex = 1, TabStop = false, AccessibleName = "Optional support"
            };
            var button = new Button {
                Text = "&" + Title, AccessibleName = Title, AccessibleDescription = Description,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8,3,8,3),
                UseVisualStyleBackColor = true, ForeColor = SystemColors.ControlText,
                TabIndex = 0, TabStop = true
            };
            button.Click += delegate { launch(); };
            var notice = new Label {
                AutoSize = true, Text = Description, TabStop = false, Margin = new Padding(3,4,3,0)
            };
            bar.Controls.Add(button);
            bar.Controls.Add(notice);
            bar.SizeChanged += delegate { notice.MaximumSize = new Size(Math.Max(100,bar.ClientSize.Width-12),0); };
            return bar;
        }
    }
}
