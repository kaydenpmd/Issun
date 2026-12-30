using System.Reflection;
using Issun.Core;
using Issun.ViewModels;

namespace Issun.ViewModels
{
    /// <summary>What MainViewModel.Settings.cs, linked into these tests, needs of the rest of its class. The rest needs WinUI.</summary>
    public sealed partial class MainViewModel(IIssunHost host) : Observable
    {
        private readonly IIssunHost _host = host;
    }
}

namespace Issun.Core.Tests.ViewModels
{
    /// <summary>The switch and the tray menu's check mark, on a stand-in for Windows. The real registry keys aren't touched.</summary>
    public class StartWithWindowsTests
    {
        private readonly IIssunHost _host = DispatchProxy.Create<IIssunHost, Windows>();
        private readonly MainViewModel _window;

        public StartWithWindowsTests() => _window = new MainViewModel(_host);

        private Windows Outside => (Windows)_host;

        [Fact]
        public void The_tray_menu_shows_a_change_made_outside_Issun()
        {
            Assert.False(_window.ReadStartWithWindows());
            var raised = new List<string?>();
            _window.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            Outside.StartsIssun = true;

            Assert.True(_window.ReadStartWithWindows());
            Assert.True(_window.StartWithWindows);
            Assert.Equal([nameof(MainViewModel.StartWithWindows)], raised);
        }

        [Fact]
        public void A_change_on_its_way_to_Windows_shows_as_asked()
        {
            Outside.Takes.Reset();

            _window.ChangeStartWithWindows(true, "settings");

            Assert.True(_window.ReadStartWithWindows());
            Assert.False(Outside.StartsIssun);
            Outside.Takes.Set();
            Assert.True(SpinWait.SpinUntil(() => Outside.StartsIssun, TimeSpan.FromSeconds(10)));
        }

        /// <summary>A host with Start with Windows alone, which takes a change once <see cref="Takes"/> is set.</summary>
        public class Windows : DispatchProxy
        {
            public volatile bool StartsIssun;
            public readonly ManualResetEventSlim Takes = new(true);

            protected override object? Invoke(MethodInfo? method, object?[]? args)
            {
                switch (method!.Name)
                {
                    case "get_StartWithWindows":
                        return StartsIssun;
                    case "set_StartWithWindows":
                        Takes.Wait();
                        StartsIssun = (bool)args![0]!;
                        return null;
                    default:
                        throw new NotSupportedException(method.Name);
                }
            }
        }
    }
}
