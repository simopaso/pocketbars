// "Find the best spot": large live signal numbers while the router is moved around, and a list of the places tried.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Pocketbars
{
    class Spot
    {
        public string Name, Network;
        public double Dbm;

        /// <summary>How a reading compares with the best place on the same network; 4G and 5G numbers cannot be compared.</summary>
        public static string Compare(IEnumerable<Spot> spots, string network, double dbm)
        {
            Spot best = spots.Where(s => s.Network == network).OrderByDescending(s => s.Dbm).FirstOrDefault();
            if (best == null) return spots.Any() ? "First reading on " + network + ", so nothing to compare yet." : "Save this spot, then move the router and compare.";
            double d = Math.Round(dbm - best.Dbm);
            if (Math.Abs(d) < 2) return "About the same as the best so far (" + best.Name + ").";
            return Math.Abs(d) + " dB " + (d > 0 ? "better" : "weaker") + " than the best so far (" + best.Name + ").";
        }
    }

    partial class Shell
    {
        readonly List<Spot> spots = new List<Spot>();
        /// <summary>The signal is read every second while a place is being looked for.</summary>
        bool spotting;

        UIElement SpotCard(Action done)
        {
            spotting = true;
            Queue<double> recent = new Queue<double>();
            string network = "";
            TextBlock big = Ui.Text("\u2014", "Headline"), word = Ui.Text("", "Title"), compare = Ui.Text("", "Body");
            big.FontSize = 84;
            AutomationProperties.SetLiveSetting(compare, AutomationLiveSetting.Polite);
            SignalBars bars = new SignalBars { Width = 92, Height = 56, VerticalAlignment = VerticalAlignment.Center };
            StackPanel list = new StackPanel();
            TextBox name = new TextBox { MaxLength = 40 };
            Button clear = null;
            Action show = delegate
            {
                compare.Text = recent.Count == 0 ? "No signal here." : Spot.Compare(spots, network, recent.Average());
                list.Children.Clear();
                foreach (IGrouping<string, Spot> g in spots.GroupBy(x => x.Network))
                    foreach (Spot x in g.OrderByDescending(x => x.Dbm))
                        list.Children.Add(Ui.Item(x.Name, x == g.OrderByDescending(y => y.Dbm).First() ? "Best on " + x.Network : x.Network, Ui.Text(x.Dbm + " dBm", "Title")));
                clear.Visibility = spots.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            };
            Button save = Ui.Button("Save this spot", "Filled", delegate
            {
                if (recent.Count < 3) { Snack("Hold the router still for a few seconds first."); return; }
                spots.Add(new Spot { Name = name.Text.Trim() == "" ? "Spot " + (spots.Count + 1) : name.Text.Trim(), Network = network, Dbm = Math.Round(recent.Average()) });
                name.Text = "";
                show();
            });
            clear = Ui.Button("Clear the list", "TextButton", delegate { spots.Clear(); show(); });
            onStatus.Add(s =>
            {
                double dbm = Format.Number(Dbm(s));
                string now = Format.Generation(V(s, "network_type"));
                if (now != network || dbm >= 0) recent.Clear();
                network = now;
                if (dbm < 0) recent.Enqueue(dbm);
                if (recent.Count > 5) recent.Dequeue(); // about five seconds, because single readings jump
                double average = recent.Count == 0 ? 0 : Math.Round(recent.Average());
                big.Text = recent.Count == 0 ? "\u2014" : average + " dBm";
                word.Text = recent.Count == 0 ? "No signal" : (average >= -90 ? "Good" : average >= -110 ? "Fair" : "Weak") + ", " + network;
                bars.Level = (int)Format.Number(V(s, "signalbar"));
                show();
            });
            show();
            timer.Interval = TimeSpan.FromSeconds(1);
            return Ui.Card(Heading("Find the best spot"),
                Ui.Text("Move the router and hold it still for about five seconds. The closer the number is to zero, the better.", "Hint"),
                Ui.Row(24, big, bars), word, compare, Ui.Field("Where is the router now?", name), Ui.Buttons(save, Ui.Button("Done", "Tonal", delegate { spotting = false; done(); }), clear), list);
        }
    }
}
