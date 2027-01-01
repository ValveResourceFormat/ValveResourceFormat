using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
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

        /// <summary>Callback that loads the rest of the view, or null.</summary>
        public Func<Task>? Loading { get; init; }

        /// <summary>Whether the loading panel covers the view, as before the first picture of a viewer.</summary>
        public bool IsCovered { get; set; }

        public override bool IsReady => !IsCovered;

        public override Task LoadAsync(Job job) => Loading == null ? Task.CompletedTask : job.Wait(Loading());

        /// <summary>Callback that returns whether the user may close the tab, or null to agree.</summary>
        public Func<Job, Task<bool>>? Confirming { get; init; }

        /// <summary>Callback for <see cref="Start"/>, or null.</summary>
        public Action? Starting { get; init; }

        /// <summary>Callback for <see cref="Stop"/>, or null.</summary>
        public Action? Stopping { get; init; }

        public override void Start() => Starting?.Invoke();

        public override void Stop() => Stopping?.Invoke();

        public override void Build(Ui ui) => build?.Invoke(ui);

        public override Task<bool> ConfirmCloseAsync(Job job) => Confirming?.Invoke(job) ?? base.ConfirmCloseAsync(job);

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
