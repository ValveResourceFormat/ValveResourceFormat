using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>View whose content a test builds.</summary>
    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="build">Callback that builds the content, or null for none.</param>
    internal sealed class TestView(Tab tab, Action<Ui>? build = null) : View(tab)
    {
        public bool IsDisposed { get; private set; }

        /// <summary>Callback for when the tab closes the view, or null.</summary>
        public Func<Task>? Closing { get; init; }

        public override void Build(Ui ui) => build?.Invoke(ui);

        public override async ValueTask DisposeAsync()
        {
            await base.DisposeAsync();
            IsDisposed = true;

            if (Closing != null)
            {
                await Closing();
            }
        }
    }
}
