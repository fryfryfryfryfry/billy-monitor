using System;
using System.Drawing;
using System.Windows.Forms;
using Billy;

internal static class SupportTests
{
    static int checks;
    static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
        checks++;
    }
    [STAThread]
    static void Main()
    {
        var dest = SupportPage.Destination();
        Require(dest.UseShellExecute && dest.Verb == "open", "Use default browser");
        Require(dest.FileName == "https://200iqworks.com/billy-monitor/#support" &&
            dest.Arguments == "" && new Uri(dest.FileName).Query == "", "Fixed HTTPS destination");
        Require(SupportPage.Title == "Support Billy's Monitor…" && SupportPage.Description.Contains("200 IQ, LLC") &&
            SupportPage.Description.Contains("no extra features") && SupportPage.Description.Contains("browser"),
            "Name and payment disclosure");
        int opened = 0;
        using (var test = new Form())
        using (var footer = SupportPage.Footer(delegate { opened++; }))
        {
            test.Controls.Add(footer);
            var button = (Button)footer.Controls[0];
            Require(button.TabStop && button.Text == "&" + SupportPage.Title &&
                button.AccessibleName == SupportPage.Title && button.AccessibleDescription == SupportPage.Description,
                "Keyboard access and label");
            foreach (int width in new[] { 360, 520, 715, 1120 })
            {
                test.Size = new Size(width, 530);
                test.Padding = new Padding(20);
                test.PerformLayout();
                footer.PerformLayout();
                Require(button.Right <= footer.Width && footer.Controls[1].Bottom <= footer.Height,
                    "Footer and disclosure fit");
            }
            Require(opened == 0, "No launch during dialog construction or resize");
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(button,new object[] { EventArgs.Empty });
            Require(opened == 1, "One explicit activation");
        }
        using(var board = new Dashboard())
        using(var b = new Bitmap(1527,1108))
        using(var g = Graphics.FromImage(b))
        {
            foreach (int theme in new[] {0,1,2}) foreach (int page in new[] {0,1,2,3,4})
            {
                board.GoTo(page);
                board.Palette(theme == 1,theme == 2);
                board.Render(g,1527,1108);
                Require(board.buttons.ContainsKey("support") == (page == 4 && SupportPage.Offered), "Settings in a direct build only");
                if (page != 4 || !SupportPage.Offered) continue;
                var area=board.buttons["support"];
                Require(board.labels["support"].Contains(SupportPage.Description) && board.keys.Contains("support"),
                    "Screen reader disclosure and keyboard focus");
                Require(area.Left > board.buttons["defaults"].Right && area.Right < board.buttons["back"].Left,
                    "No overlap");
            }
        }
        Console.WriteLine("Support tests passed: "+checks);
    }
}
