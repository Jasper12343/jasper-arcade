using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Jasper Arcade")]
[assembly: AssemblyProduct("Jasper Arcade")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Arcade
{
    class Card
    {
        public Game Game; public Border Root; public Button Play; public TextBlock Note; public ProgressBar Bar; public Image Cover;
        public bool Busy;
    }

    class Shell : Window
    {
        readonly Store store;
        readonly WrapPanel shelf = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        readonly TextBlock status = new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        readonly Button retry;
        readonly List<Card> cards = new List<Card>();
        bool working;

        static Brush Paint(string hex) { var b = (Brush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
        static readonly Brush Ink = Paint("#17324D"), Soft = Paint("#4C6478"), Sky = Paint("#DDF1FA"), Sun = Paint("#FFC933"), SunDark = Paint("#F2B200"), Off = Paint("#E3E9ED");

        public Shell(Store store)
        {
            this.store = store;
            Title = "Jasper Arcade"; Width = 1120; Height = 620; MinWidth = 420; MinHeight = 480; Background = Sky; Foreground = Ink;
            FontFamily = new FontFamily("Segoe UI"); WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            try { Icon = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("icon"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); } catch (Exception) { }

            retry = MakeButton("Try again"); retry.Visibility = Visibility.Collapsed; retry.Margin = new Thickness(16, 0, 0, 0);
            retry.Click += (s, e) => Sync();
            var top = new DockPanel { Margin = new Thickness(32, 24, 32, 12) };
            var name = new TextBlock { Text = "Jasper Arcade", FontSize = 30, FontWeight = FontWeights.Bold };
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            right.Children.Add(status); right.Children.Add(retry);
            DockPanel.SetDock(name, Dock.Left); top.Children.Add(name); top.Children.Add(right);
            var page = new DockPanel(); DockPanel.SetDock(top, Dock.Top); page.Children.Add(top);
            page.Children.Add(new ScrollViewer { Content = shelf, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16, 0, 16, 16) });
            Content = page;

            Loaded += (s, e) => Sync();
            // Notices closed games, and picks up updates that were waiting for them.
            var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            clock.Tick += async (s, e) => {
                if (working) return;
                foreach (var c in cards.ToList())
                {
                    bool run = await Task.Run(() => store.Running(c.Game));
                    if (!working && !c.Busy) Show(c, run);
                }
            };
            clock.Start();
        }

        static Button MakeButton(string text)
        {
            var b = new Button { Content = text, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ink, Background = Sun, Cursor = Cursors.Hand, MinWidth = 104 };
            var edge = new FrameworkElementFactory(typeof(Border), "edge");
            edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(8)); edge.SetValue(Border.PaddingProperty, new Thickness(18, 8, 18, 9));
            edge.SetValue(Border.BorderThicknessProperty, new Thickness(2)); edge.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            edge.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var inner = new FrameworkElementFactory(typeof(ContentPresenter)); inner.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            edge.AppendChild(inner);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = edge };
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Border.BackgroundProperty, SunDark, "edge"));
            var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true }; focus.Setters.Add(new Setter(Border.BorderBrushProperty, Ink, "edge"));
            var off = new Trigger { Property = IsEnabledProperty, Value = false }; off.Setters.Add(new Setter(Border.BackgroundProperty, Off, "edge")); off.Setters.Add(new Setter(ForegroundProperty, Soft));
            t.Triggers.Add(hover); t.Triggers.Add(focus); t.Triggers.Add(off);
            b.Template = t; b.FocusVisualStyle = null; b.ClearValue(ForegroundProperty);
            return b;
        }

        Card MakeCard(Game g)
        {
            var c = new Card { Game = g };
            c.Cover = new Image { Width = 328, Height = 185, Stretch = Stretch.UniformToFill };
            var picture = new Border { Width = 328, Height = 185, CornerRadius = new CornerRadius(12, 12, 0, 0), Background = Off };
            c.Play = MakeButton("Play"); c.Play.HorizontalAlignment = HorizontalAlignment.Left;
            System.Windows.Automation.AutomationProperties.SetAutomationId(c.Play, "play-" + g.id);
            c.Play.Click += (s, e) => Start(c);
            c.Note = new TextBlock { FontSize = 13, Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(14, 0, 0, 0) };
            c.Bar = new ProgressBar { Height = 6, Maximum = 1, Foreground = SunDark, Background = Off, BorderThickness = new Thickness(0), Margin = new Thickness(0, 14, 0, 0), Visibility = Visibility.Hidden };
            var row = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; row.Children.Add(c.Play); row.Children.Add(c.Note);
            var text = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            text.Children.Add(new TextBlock { Text = g.title, FontSize = 20, FontWeight = FontWeights.Bold });
            text.Children.Add(new TextBlock { Text = g.tagline, FontSize = 14, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Height = 40, Margin = new Thickness(0, 4, 0, 0) });
            text.Children.Add(row); text.Children.Add(c.Bar);
            var all = new StackPanel(); all.Children.Add(picture); all.Children.Add(text);
            c.Root = new Border { Width = 328, Margin = new Thickness(12), CornerRadius = new CornerRadius(12), Background = Brushes.White, Child = all, Tag = picture };
            return c;
        }

        void Show(Card c, bool running)
        {
            bool have = store.Installed(c.Game) != null;
            c.Play.Content = running ? "Playing" : "Play"; c.Play.IsEnabled = have && !running;
            c.Bar.Visibility = Visibility.Hidden;
            if (store.Current(c.Game)) c.Note.Text = "Version " + c.Game.version;
            else if (!have) c.Note.Text = store.Offline ? "Needs internet once" : "Waiting to install";
            else { c.Note.Text = running ? "Update waits until you close it" : "Update ready"; if (!running && !store.Offline && !working) Sync(); }
        }

        async void Sync()
        {
            if (working) return;
            working = true; retry.Visibility = Visibility.Collapsed; status.Text = "Looking for games";
            string problem = null;
            try
            {
                var games = await Task.Run(() => store.Load());
                cards.Clear(); shelf.Children.Clear();
                foreach (var g in games) { var c = MakeCard(g); cards.Add(c); shelf.Children.Add(c.Root); Show(c, false); }
                foreach (var c in cards)
                {
                    string file = await Task.Run(() => store.Cover(c.Game));
                    if (file != null) try {
                        var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(file); b.EndInit();
                        ((Border)c.Root.Tag).Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
                    } catch (Exception) { }
                }
                if (!store.Offline)
                    foreach (var c in cards.Where(x => !store.Current(x.Game)).OrderBy(x => x.Game.size).ToList())
                    {
                        status.Text = "Installing " + c.Game.title;
                        c.Busy = true; c.Play.IsEnabled = false; c.Bar.Visibility = Visibility.Visible;
                        bool running = false; string error = null; int last = -1;
                        try
                        {
                            await Task.Run(() => store.Install(c.Game, (step, part) => {
                                int now = (int)(part * 100) + step.Length * 1000; if (now == last) return; last = now;
                                Dispatcher.BeginInvoke((Action)(() => { if (c.Busy) { c.Bar.Value = part; c.Note.Text = step + " " + (int)(part * 100) + "% of " + Math.Max(1, c.Game.size / 1000000) + " MB"; } }));
                            }));
                        }
                        catch (GameRunningException) { running = true; }
                        catch (Exception e) { error = e.Message; problem = "Some games could not be installed"; }
                        c.Busy = false; Show(c, running);
                        if (error != null) c.Note.Text = error;
                    }
            }
            catch (Exception) { problem = "Connect to the internet to get the games"; }
            working = false;
            status.Text = problem ?? (store.Offline ? "Offline. Installed games still work" : "All games are ready");
            retry.Visibility = problem != null || store.Offline ? Visibility.Visible : Visibility.Collapsed;
        }

        void Start(Card c)
        {
            try { store.Launch(c.Game).Dispose(); c.Play.Content = "Playing"; c.Play.IsEnabled = false; }
            catch (Exception e) { c.Note.Text = "Could not start: " + e.Message; }
        }
    }

    static class Program
    {
        const string Raw = "https://raw.githubusercontent.com/Jasper12343/jasper-arcade/main/catalog.json";
        const string Repo = "https://github.com/Jasper12343/jasper-arcade/";

        [STAThread] static void Main()
        {
            // ARCADE_HOME lets a test use an empty folder, like a new computer.
            string home = Environment.GetEnvironmentVariable("ARCADE_HOME");
            if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JasperArcade");
            bool first;
            using (new Mutex(true, "Local\\JasperArcade", out first))
            {
                if (!first) { MessageBox.Show("Jasper Arcade is already open.", "Jasper Arcade"); return; }
                try { new Application().Run(new Shell(new Store(home, Raw, Repo))); }
                catch (Exception e) { MessageBox.Show(e.Message, "Jasper Arcade"); }
            }
        }
    }
}
