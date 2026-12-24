using SoloStone.MatchLab;
using SoloStone.Server.Host;
using SoloStone.Server.Rules;

namespace SoloStone.LocalPlay;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(new Font("Microsoft YaHei UI", 10f));
        try
        {
            RulesetCatalog.UseLocalClassicCache();
            using var practice = new LocalPractice();
            using var seat = new SeatForm(practice.Endpoint, joining: false, pair: false, offline: true);
            seat.StartPosition = FormStartPosition.CenterScreen;
            var area = Screen.PrimaryScreen!.WorkingArea;
            seat.Size = new Size(Math.Min(area.Width, 1050), Math.Min(area.Height, 980));
            Application.Run(seat);
            return 0;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            MessageBox.Show(e.Message, "离线练习启动失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}
