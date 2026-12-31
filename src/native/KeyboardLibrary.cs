using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Nut65Desk
{
    internal static class PetViews
    {
        internal static readonly string[] Ids = { "top", "typing", "front", "left", "rear" };
        internal static readonly string[] Names = { "俯视", "打字视角", "前斜视", "左前斜视", "后斜视" };
    }

    internal static class Effects
    {
        internal static readonly string[] Ids = { "tone", "color", "opacity" };
        internal static readonly string[] Names = { "原色深压", "整键琥珀", "半透明变实" };
        internal static string Atlas(bool clear, string effect)
        {
            if (Array.IndexOf(Ids, effect) < 0) throw new ArgumentOutOfRangeException("effect");
            return "atlas" + (clear ? "" : "-dark") + (effect == "color" ? "" : "-" + effect);
        }
    }

    internal static class AmbientLights
    {
        internal const string Rainbow = "rainbow", Red = "red", Ripple = "ripple", Off = "off";
        internal static bool IsKnown(string mode) { return mode == Rainbow || mode == Red || mode == Ripple || mode == Off; }
    }

    public sealed class KeyboardCapabilities
    {
        public string[] modes { get; set; }
        public string[] views { get; set; }
        public string[] pawViews { get; set; }
        public string[] effects { get; set; }
        public string[] lighting { get; set; }
    }

    public sealed class KeyboardMenuPath
    {
        public string model { get; set; }
        public string color { get; set; }
        public string keycaps { get; set; }

        internal static KeyboardMenuPath ForPackage(KeyboardPackage item)
        {
            var path = item.menu;
            if (path == null || !Valid(path.model) || !Valid(path.color) || !Valid(path.keycaps))
                return new KeyboardMenuPath { model = item.name.Trim(), color = "默认配色", keycaps = "默认键帽" };
            return new KeyboardMenuPath { model = path.model.Trim(), color = path.color.Trim(), keycaps = path.keycaps.Trim() };
        }

        private static bool Valid(string text)
        {
            return !String.IsNullOrWhiteSpace(text) && !text.Any(Char.IsControl);
        }
    }

    public sealed class KeyboardPackage
    {
        public string id { get; set; }
        public string name { get; set; }
        public KeyboardMenuPath menu { get; set; }
        public int formatVersion { get; set; }
        public KeyboardCapabilities capabilities { get; set; }
        internal string Folder;
        internal bool Has2D;
        internal string[] Views, SupportedEffects, Lights;

        internal string EffectFor(string requested)
        {
            return SupportedEffects.Contains(requested) ? requested : SupportedEffects[0];
        }
    }

    internal sealed class KeyboardLibrary
    {
        // A previous gallery release installed these IDs. Keep existing files intact
        // but omit them from the tray, cached catalogs, favorites and batch downloads.
        private static readonly HashSet<string> ArchivedIds=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "evo75-ice-bird","evo75-ice-calkis","evo75-ice-skyline","evo75-ice-hardcourt",
            "dp104-blue-bird","dp104-blue-calkis","dp104-blue-skyline","dp104-blue-hardcourt",
            "qk100mk2-ancore-light","qk100mk2-supernova","qk100mk2-skyline","qk100mk2-hose"
        };
        internal static bool IsArchived(string id) { return ArchivedIds.Contains(id); }

        private readonly string builtin;
        internal readonly string UserFolder;
        internal KeyboardLibrary(string bundledFolder, string userFolder)
        {
            builtin = bundledFolder;
            UserFolder = userFolder;
        }
        internal static KeyboardPackage ReadPackage(string dir)
        {
            var item = new JavaScriptSerializer().Deserialize<KeyboardPackage>(
                File.ReadAllText(Path.Combine(dir, "keyboard.json")));
            if (item == null || item.formatVersion != 1 || String.IsNullOrWhiteSpace(item.id) ||
                String.IsNullOrWhiteSpace(item.name) || !File.Exists(Path.Combine(dir, "layout.json"))) return null;
            item.menu = KeyboardMenuPath.ForPackage(item);
            var cap = item.capabilities ?? new KeyboardCapabilities();
            var modes = cap.modes ?? new[] { "2d", "3d" };
            item.SupportedEffects = (cap.effects ?? Effects.Ids).Intersect(Effects.Ids).ToArray();
            if (item.SupportedEffects.Length == 0) return null;
            item.Has2D = modes.Contains("2d") && item.SupportedEffects.All(effect =>
                new[]{false, true}.All(clear => {
                    string atlas = Path.Combine(dir, Effects.Atlas(clear, effect));
                    return File.Exists(atlas + ".svg") || File.Exists(atlas + ".png");
                }));
            string baked = Path.Combine(dir, "baked");
            item.Views = modes.Contains("3d") ? (cap.views ?? PetViews.Ids).Intersect(PetViews.Ids)
                .Where(view => new[]{"case.png", "atlas.png", "view.json"}.All(name =>
                    File.Exists(Path.Combine(baked, view, name)))).ToArray() : new string[0];
            if (!item.Has2D && item.Views.Length == 0) return null;
            item.Lights = (cap.lighting ?? new[]{AmbientLights.Off, AmbientLights.Rainbow})
                .Where(AmbientLights.IsKnown).Distinct().ToArray();
            bool leds = item.Views.Any(view => BakedLeds.Available(Path.Combine(baked, view)));
            bool rainbow = leds || (File.Exists(Path.Combine(baked, "ambient.json")) && item.Views.Any(view =>
                new[]{"ambient.json","ambient.png","ambient-case.png"}.All(name => File.Exists(Path.Combine(baked,view,name)))));
            bool red = rainbow || (item.Lights.Contains(AmbientLights.Red) &&
                item.Views.Any(view => BakedSurface.HasRedPair(Path.Combine(baked,view))));
            item.Lights = item.Lights.Where(mode => mode == AmbientLights.Off ||
                (mode == AmbientLights.Red ? red : mode == AmbientLights.Rainbow ? rainbow : leds)).ToArray();
            // Existing illuminated packages can hold their light maps at a fixed
            // colour. Respect packages which explicitly disable all lighting.
            if (!item.Lights.Contains(AmbientLights.Red) && item.Lights.Any(mode => mode != AmbientLights.Off))
                item.Lights = item.Lights.Concat(new[]{AmbientLights.Red}).ToArray();
            // Always allow turning the lights off, even for older custom packages.
            if (!item.Lights.Contains(AmbientLights.Off))
                item.Lights = new[]{AmbientLights.Off}.Concat(item.Lights).ToArray();
            item.Folder = dir;
            return item;
        }
        internal List<KeyboardPackage> Scan()
        {
            var found = new Dictionary<string, KeyboardPackage>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in new[] { builtin, UserFolder })
            {
                if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string dir in dirs)
                {
                    try
                    {
                        var item = ReadPackage(dir);
                        if (item == null || IsArchived(item.id) || !String.Equals(Path.GetFileName(dir), item.id, StringComparison.OrdinalIgnoreCase) ||
                            found.ContainsKey(item.id)) continue;
                        found.Add(item.id, item);
                    }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException || e is FormatException)) throw;
                    }
                }
            }
            return found.Values.OrderBy(k => k.name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }

    public sealed class Preferences
    {
        internal const int MinSizePercent = 10;
        internal const int DefaultSizePercent = 22;
        internal const int MaxSizePercent = 70;
        internal const int MinBrightness = 50;
        internal const int DefaultBrightness = 100;
        internal const int MaxBrightness = 200;
        public string keyboard { get; set; }
        public string effect { get; set; }
        public bool clearGaps { get; set; }
        public double size { get; set; }
        public int brightness { get; set; }
        public int? x { get; set; }
        public int? y { get; set; }
        public bool unlocked { get; set; }
        public string displayMode { get; set; }
        public string fixedView { get; set; }
        public bool typingPaws { get; set; }
        public Dictionary<string, string> lightingByKeyboard { get; set; }
        public Preferences()
        {
            keyboard = "mint68"; effect = "tone"; clearGaps = true; size = DefaultSizePercent / 100.0;
            brightness = DefaultBrightness; displayMode = "2d"; fixedView = "top"; typingPaws = true;
            lightingByKeyboard = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        internal string LightFor(string keyboardId)
        {
            string mode;
            return lightingByKeyboard.TryGetValue(keyboardId, out mode) ? mode : AmbientLights.Off;
        }
        internal static Preferences Read(string path)
        {
            try
            {
                var serializer = new JavaScriptSerializer();
                var fields = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                if (fields == null) return new Preferences();
                object value;
                // Carry the original tray choice forward, including an explicit opt-out.
                if (!fields.TryGetValue("typingPaws", out value) || !(value is bool))
                {
                    fields.Remove("typingPaws");
                    if (fields.TryGetValue("kick75Paws", out value) && value is bool)
                        fields["typingPaws"] = value;
                }
                fields.Remove("kick75Paws");
                if (fields.TryGetValue("brightness", out value) &&
                    (!(value is int) || (int)value < MinBrightness || (int)value > MaxBrightness))
                    fields.Remove("brightness");
                if (fields.TryGetValue("size", out value))
                {
                    // Existing settings store a fraction of the working area (e.g. 0.22).
                    double fraction;
                    if (Double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out fraction) &&
                        fraction >= MinSizePercent / 100.0 && fraction <= MaxSizePercent / 100.0)
                        fields["size"] = Math.Round(fraction * 100, MidpointRounding.AwayFromZero) / 100;
                    else
                        fields.Remove("size");
                }
                // An invalid or newer light setting must not reset position, size or other preferences.
                fields.TryGetValue("lightingByKeyboard", out value);
                var savedLights = value as IDictionary<string, object>;
                fields.Remove("lightingByKeyboard");
                var p = serializer.ConvertToType<Preferences>(fields);
                if (savedLights != null)
                    foreach (var pair in savedLights)
                    {
                        string mode = pair.Value as string;
                        if (!String.IsNullOrWhiteSpace(pair.Key) && AmbientLights.IsKnown(mode))
                            p.lightingByKeyboard[pair.Key] = mode;
                    }
                if (Array.IndexOf(Effects.Ids, p.effect) < 0) p.effect = "tone";
                if (p.displayMode != "3d") p.displayMode = "2d";
                if (Array.IndexOf(PetViews.Ids, p.fixedView) < 0) p.fixedView = "top";
                return p;
            }
            catch (Exception e)
            {
                if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidOperationException) return new Preferences();
                throw;
            }
        }
        internal void Write(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
