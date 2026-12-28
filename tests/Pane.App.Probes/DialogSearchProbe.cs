using Pane.Contracts;
using Microsoft.UI.Xaml;

namespace Pane
{
    public sealed partial class App
    {
        async Task ProbeDialogEdits()
        {
            try
            {
                var sample = new DesignData.DialogSearchSample("open");
                var work = WorkAreaOf(0);
                EnsureDialogBar();
                var view = dialogBarView!;
                foreach (var up in new[] { true, false })
                {
                    var info = sample.Current! with { Top = work.Top + 145, Bottom = work.Bottom - (up ? 40 : 420) };
                    dialogBarInfo = info;
                    PlaceDialogBar(info);
                    await Task.Delay(300);
                    await view.CheckDialogEdits(up, sample);
                }
                File.WriteAllText(output + ".dialog-edits-result", "PASS up/down focus history overflow filter burst clear");
            }
            catch (Exception e) { File.WriteAllText(output + ".error", e.ToString()); }
            finally { HideDialogBar(); }
        }
    }
}

namespace Pane.Views
{
    public sealed partial class DialogSearchView
    {
        internal async Task CheckDialogEdits(bool up, IDialogSearch sample)
        {
            int reads = 0, queries = 0;
            Entries = () =>
            {
                reads++;
                return Enumerable.Range(0, 20).Select(i => new FolderJumpEntry($@"D:\Demo\{i}", $"Demo {i}", FolderJumpSource.Recent)).ToArray();
            };
            Search = (text, dialog, token) =>
            {
                queries++;
                return sample.SearchAsync(text, dialog, 12, token);
            };
            void CheckHead()
            {
                UpdateLayout();
                double y = Head.TransformToVisual(Root).TransformPoint(default).Y;
                if (Up != up || Head.ActualHeight < 39 || y < -1 || y + Head.ActualHeight > Root.ActualHeight + 1 ||
                    Math.Abs(y - (up ? Root.ActualHeight - CollapsedHeight : 0)) > 1)
                    throw new InvalidOperationException($"up={Up} expected={up} y={y} head={Head.ActualHeight} root={Root.ActualHeight}");
            }
            FocusSearch();
            await Task.Delay(200);
            CheckHead();
            if (Expanded || reads != 0 || queries != 0 || Input.FocusState == FocusState.Unfocused)
                throw new InvalidOperationException("Empty focus");
            ShowHistory();
            await Task.Delay(250);
            CheckHead();
            if (reads != 1 || items.Count != 20 || Scroller.ScrollableHeight <= 0)
                throw new InvalidOperationException("History overflow");
            foreach (var text in new[] { "p", "pr", "pro", "proj", "pro", "proj" })
            {
                SetQuery(text);
                await Task.Delay(15);
            }
            for (int i = 0; i < 100 && displayedQuery != "proj"; i++) await Task.Delay(20);
            CheckHead();
            if (displayedQuery != "proj" || queries != 1 || reads != 1 || !items.Any(x => x.Item.Name.EndsWith(".png")) ||
                items.Any(x => x.Item.Group == "recent" || x.Item.Name.EndsWith(".xlsx")))
                throw new InvalidOperationException($"Search result queries={queries} reads={reads} count={items.Count}");
            SetQuery("");
            await Task.Delay(200);
            CheckHead();
            if (Expanded || reads != 1 || queries != 1) throw new InvalidOperationException("Clear");
            BeginComposition();
            SetQuery("拼");
            await Task.Delay(220);
            if (Expanded || queries != 1) throw new InvalidOperationException("IME preedit searched");
            SetQuery("拼音");
            EndComposition();
            for (int i = 0; i < 100 && displayedQuery != "拼音"; i++) await Task.Delay(20);
            if (displayedQuery != "拼音" || queries != 2) throw new InvalidOperationException("IME commit");
            var root = System.IO.Directory.CreateTempSubdirectory("PaneBrowse-");
            var previous = Browse;
            try
            {
                var child = root.CreateSubdirectory("层一");
                child.CreateSubdirectory("层二");
                root.CreateSubdirectory("Other");
                Browse = (_, _) => Task.FromResult(true);
                await EnterDirectory(root.FullName);
                SetQuery("层");
                for (int i = 0; i < 100 && displayedQuery != "层"; i++) await Task.Delay(20);
                if (items.Count != 1 || items[0].Item.Name != "层一") throw new InvalidOperationException("Scoped search");
                Browse = (_, _) => Task.FromResult(false);
                await EnterDirectory(items[0].Item.Path);
                if (directory != root.FullName || Input.Text != "层" || items.Count != 1 || browsing != null)
                    throw new InvalidOperationException("Failed navigation changed the search context");
                Browse = (_, _) => Task.FromResult(true);
                await EnterDirectory(items[0].Item.Path);
                for (int i = 0; i < 100 && displayedQuery != ""; i++) await Task.Delay(20);
                if (items.Count != 1 || items[0].Item.Name != "层二" || queries != 2) throw new InvalidOperationException("Drill down");
            }
            finally { Browse = previous; ResetSearch(); root.Delete(true); }
        }
    }
}
