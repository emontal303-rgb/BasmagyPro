using System.Windows.Controls;
using System.Windows.Threading;

namespace BasmagyPro.Desktop.Services;

public static class DataGridHelper
{
    public static void ForceRefreshLayout(DataGrid grid)
    {
        if (!grid.IsLoaded) return;

        grid.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (grid.Columns.Count == 0) return;

            var widths = grid.Columns.Select(c => c.Width).ToList();
            for (int i = 0; i < grid.Columns.Count; i++)
                grid.Columns[i].Width = new DataGridLength(0);

            grid.UpdateLayout();

            for (int i = 0; i < grid.Columns.Count; i++)
                grid.Columns[i].Width = widths[i];

            grid.UpdateLayout();
        });
    }
}
