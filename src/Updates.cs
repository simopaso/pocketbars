// Looks for a newer version of this app on GitHub. It only tells about it; downloading is up to the user.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Pocketbars
{
    static class Updates
    {
        public static string Address = "https://api.github.com/repos/simopaso/pocketbars/releases/latest";
        public const string Page = "https://github.com/simopaso/pocketbars/releases/latest";
        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

        /// <summary>The newest version if it is newer than this one, otherwise null. Throws WebException without a connection.</summary>
        public static string Newer()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(Address);
            r.UserAgent = "Pocketbars";
            r.Timeout = r.ReadWriteTimeout = 10000;
            string json;
            try { using (WebResponse a = r.GetResponse()) using (StreamReader s = new StreamReader(a.GetResponseStream())) json = s.ReadToEnd(); }
            catch (IOException ex) { throw new WebException(ex.Message, ex); }
            catch (WebException ex)
            {
                HttpWebResponse a = ex.Response as HttpWebResponse;
                if (a != null && a.StatusCode == HttpStatusCode.NotFound) return null; // nothing released yet
                throw;
            }
            return Pick(json, Current);
        }

        public static string Pick(string json, Version current)
        {
            Dictionary<string, object> d;
            try { d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>; }
            catch (ArgumentException) { return null; }
            object tag;
            if (d == null || !d.TryGetValue("tag_name", out tag)) return null;
            Match m = Regex.Match(tag as string ?? "", @"^v?(\d{1,5}\.\d{1,5}\.\d{1,5})$");
            return m.Success && new Version(m.Groups[1].Value + ".0") > current ? m.Groups[1].Value : null;
        }
    }

    partial class Shell
    {
        string newVersion;
        DateTime updateAsked = DateTime.MinValue;

        /// <summary>Asks at most once a day, and only while the router is online.</summary>
        void LookForUpdate()
        {
            if (!settings.Updates || !connected || (DateTime.UtcNow - updateAsked).TotalHours < 24) return;
            Task ignored = AskForUpdate();
        }

        /// <summary>Returns an error message, or null when GitHub answered.</summary>
        async Task<string> AskForUpdate()
        {
            updateAsked = DateTime.UtcNow;
            try { newVersion = await Task.Run(new Func<string>(Updates.Newer)); return null; }
            catch (WebException) { return "GitHub could not be reached."; }
        }

        static void OpenDownloads() { System.Diagnostics.Process.Start(Updates.Page); }

        Border NewVersionCard()
        {
            Border card = Ui.Card(Ui.Item("New version of this app", "Download it from GitHub and replace the old file.", Ui.Button("Open", "Tonal", OpenDownloads)));
            Action show = delegate { card.Visibility = newVersion == null ? Visibility.Collapsed : Visibility.Visible; };
            show();
            onStatus.Add(s => show());
            return card;
        }

        Border AboutCard()
        {
            CheckBox look = Ui.Switch(settings.Updates);
            look.Click += delegate { settings.Updates = look.IsChecked == true; Snack(settings.Save()); if (!settings.Updates) newVersion = null; };
            Button check = null;
            check = Ui.Button("Check now", "Tonal", async delegate
            {
                check.IsEnabled = false;
                string error = await AskForUpdate();
                check.IsEnabled = true;
                Snack(error ?? (newVersion == null ? "You have the newest version" : "Version " + newVersion + " is available"));
            });
            return Ui.Card(Heading("About this app"), Fact("Version", Updates.Current.ToString(3)),
                Ui.Item("Look for new versions", "Asks GitHub once a day. Nothing about you or your router is sent.", look),
                Ui.Buttons(check, Ui.Button("Open downloads", "TextButton", OpenDownloads)));
        }
    }
}
