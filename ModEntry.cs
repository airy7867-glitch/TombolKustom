using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace TombolKustom
{
    public class ButtonData
    {
        public string Label { get; set; } = "";   // kosong = pakai nama key
        public string Key { get; set; } = "F1";   // "F8", "LeftShift + F8", atau "EDIT"
        public int X { get; set; } = 200;
        public int Y { get; set; } = 200;
        public int Width { get; set; } = 96;
        public int Height { get; set; } = 72;
        public int Roundness { get; set; } = 16;
        public float Opacity { get; set; } = 0.9f;
    }

    public class ModConfig
    {
        public bool ShowInMenus { get; set; } = false;
        public List<ButtonData> Buttons { get; set; } = new()
        {
            new() { Key = "EDIT", X = 16, Y = 200 },
            new() { Key = "F1", X = 16, Y = 288 }
        };
    }

    public class ModEntry : Mod
    {
        internal ModConfig Config;
        private readonly Dictionary<(int, int, int), Texture2D> textures = new();

        public override void Entry(IModHelper helper)
        {
            Config = helper.ReadConfig<ModConfig>();
            Config.Buttons ??= new();
            Config.Buttons.RemoveAll(b => b == null);
            if (!Config.Buttons.Any(b => b.Key == "EDIT"))
                Config.Buttons.Insert(0, new ButtonData { Key = "EDIT", X = 16, Y = 200 });
            foreach (var b in Config.Buttons)
            {
                b.Width = Math.Clamp(b.Width, 40, 400);
                b.Height = Math.Clamp(b.Height, 40, 400);
                b.Opacity = Math.Clamp(b.Opacity, 0.2f, 1f);
                if (b.Key != "EDIT" && ParseKeys(b.Key) == null)
                    Monitor.Log($"Key tidak dikenal di config: '{b.Key}'", LogLevel.Warn);
            }

            helper.Events.Input.ButtonPressed += OnButtonPressed;
            helper.Events.Display.RenderedHud += (_, e) =>
            {
                if (Context.IsWorldReady && Game1.activeClickableMenu == null && !Game1.eventUp)
                    DrawAll(e.SpriteBatch);
            };
            helper.Events.Display.RenderedActiveMenu += (_, e) =>
            {
                if (Context.IsWorldReady && Config.ShowInMenus && Game1.activeClickableMenu is not EditorMenu)
                    DrawAll(e.SpriteBatch);
            };
        }

        internal void Save() => Helper.WriteConfig(Config);

        internal static List<SButton> ParseKeys(string text)
        {
            var keys = new List<SButton>();
            foreach (string part in (text ?? "").Split('+'))
            {
                if (!Enum.TryParse(part.Trim(), true, out SButton key) || key == SButton.None)
                    return null;
                keys.Add(key);
            }
            return keys;
        }

        internal static Rectangle Bounds(ButtonData b) => new(
            Math.Clamp(b.X, 0, Math.Max(0, Game1.uiViewport.Width - b.Width)),
            Math.Clamp(b.Y, 0, Math.Max(0, Game1.uiViewport.Height - b.Height)),
            b.Width, b.Height);

        private void OnButtonPressed(object sender, ButtonPressedEventArgs e)
        {
            if (e.Button != SButton.MouseLeft || !Context.IsWorldReady)
                return;
            var menu = Game1.activeClickableMenu;
            if (menu is EditorMenu || (menu != null && !Config.ShowInMenus) || (menu == null && (Game1.eventUp || !Game1.displayHUD)))
                return;

            Vector2 pos = e.Cursor.GetScaledScreenPixels();
            var hit = Config.Buttons.LastOrDefault(b => Bounds(b).Contains((int)pos.X, (int)pos.Y));
            if (hit == null)
                return;

            Helper.Input.Suppress(e.Button); // supaya tap tidak tembus ke game
            Game1.playSound("smallSelect");

            if (hit.Key == "EDIT")
            {
                if (menu == null)
                    Game1.activeClickableMenu = new EditorMenu(this);
                return;
            }

            var keys = ParseKeys(hit.Key);
            // metode internal SMAPI; harus reflection biasa karena helper.Reflection menolak akses ke SMAPI
            MethodInfo press = Game1.input.GetType().GetMethod("OverrideButton");
            if (keys == null || press == null)
            {
                Game1.showRedMessage(keys == null ? "Key tidak dikenal" : "SMAPI ini tidak mendukung OverrideButton");
                return;
            }
            foreach (SButton key in keys)
                press.Invoke(Game1.input, new object[] { key, true });
        }

        private void DrawAll(SpriteBatch batch)
        {
            foreach (var b in Config.Buttons)
                Draw(batch, Bounds(b), b.Label?.Length > 0 ? b.Label : b.Key, b.Roundness, b.Opacity);
        }

        internal void Draw(SpriteBatch batch, Rectangle r, string label, int round, float opacity)
        {
            round = Math.Clamp(round, 0, Math.Min(r.Width, r.Height) / 2);
            if (round == 0)
                IClickableMenu.drawTextureBox(batch, Game1.menuTexture, new Rectangle(0, 256, 60, 60), r.X, r.Y, r.Width, r.Height, Color.White * opacity, 1f, false);
            else
                batch.Draw(Rounded(r.Width, r.Height, round), r, Color.White * opacity);

            Vector2 size = Game1.smallFont.MeasureString(label);
            float scale = Math.Min(1f, (r.Width - 16) / size.X);
            batch.DrawString(Game1.smallFont, label, r.Center.ToVector2() - size * scale / 2, Game1.textColor * opacity, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
        }

        // Kotak bulat dibuat dari warna bingkai + isi kotak menu bawaan game.
        private Texture2D Rounded(int w, int h, int radius)
        {
            if (textures.TryGetValue((w, h, radius), out var cached))
                return cached;
            if (textures.Count >= 40)
            {
                foreach (var t in textures.Values) t.Dispose();
                textures.Clear();
            }

            var src = new Color[60 * 60];
            Game1.menuTexture.GetData(0, new Rectangle(0, 256, 60, 60), src, 0, src.Length);
            var data = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // jarak piksel ke tepi kotak bulat (positif = di dalam)
                    float px = x + 0.5f, py = y + 0.5f;
                    float dx = Math.Max(0, Math.Max(radius - px, px - (w - radius)));
                    float dy = Math.Max(0, Math.Max(radius - py, py - (h - radius)));
                    float depth = dx > 0 && dy > 0
                        ? radius - MathF.Sqrt(dx * dx + dy * dy)
                        : Math.Min(Math.Min(px, w - px), Math.Min(py, h - py));
                    if (depth >= 0)
                        data[y * w + x] = src[30 * 60 + Math.Min((int)depth, 30)];
                }
            var texture = new Texture2D(Game1.graphics.GraphicsDevice, w, h);
            texture.SetData(data);
            return textures[(w, h, radius)] = texture;
        }
    }

    internal class EditorMenu : IClickableMenu
    {
        private static readonly string[] Keys =
            Enumerable.Range(1, 12).Select(i => "F" + i)
            .Concat(Enumerable.Range('A', 26).Select(c => ((char)c).ToString()))
            .Concat(Enumerable.Range(0, 10).Select(i => "D" + i))
            .Concat("Escape Tab Space Enter Back Delete Insert Home End PageUp PageDown Up Down Left Right OemTilde OemMinus OemPlus OemOpenBrackets OemCloseBrackets OemSemicolon OemQuotes OemComma OemPeriod OemQuestion OemPipe".Split(' '))
            .ToArray();
        private static readonly string[] Mods = { "LeftShift", "LeftControl", "LeftAlt" };

        private readonly ModEntry mod;
        private int index;
        private bool moving;

        private ButtonData Current => mod.Config.Buttons[index];

        public EditorMenu(ModEntry mod)
            : base((Game1.uiViewport.Width - 600) / 2, (Game1.uiViewport.Height - 520) / 2, 600, 520, true)
        {
            this.mod = mod;
        }

        private List<(Rectangle, string, Action)> Controls()
        {
            var list = new List<(Rectangle, string, Action)>();
            void Row(int row, params (string, Action)[] items)
            {
                int w = (width - 48) / items.Length;
                for (int i = 0; i < items.Length; i++)
                    list.Add((new Rectangle(xPositionOnScreen + 24 + i * w, yPositionOnScreen + 40 + row * 64, w - 4, 56), items[i].Item1, items[i].Item2));
            }

            var b = Current;
            var buttons = mod.Config.Buttons;
            var parts = b.Key.Split('+').Select(p => p.Trim()).ToList();
            string main = parts.Last();

            void SetKey(int step)
            {
                if (b.Key == "EDIT") return;
                int i = Array.IndexOf(Keys, main);
                parts[^1] = Keys[((i + step) % Keys.Length + Keys.Length) % Keys.Length];
                b.Key = string.Join(" + ", parts);
                b.Label = "";
            }
            (string, Action) Modifier(string name, string key) => ((parts.Contains(key) ? "[x] " : "[ ] ") + name, () =>
            {
                if (b.Key == "EDIT") return;
                if (!parts.Remove(key)) parts.Insert(0, key);
                b.Key = string.Join(" + ", parts);
                b.Label = "";
            });

            Row(0, ("<", () => index = (index + buttons.Count - 1) % buttons.Count),
                   ($"{index + 1}/{buttons.Count}: {b.Key}", () => { }),
                   (">", () => index = (index + 1) % buttons.Count));
            Row(1, ("+ Baru", () => { buttons.Add(new ButtonData()); index = buttons.Count - 1; }),
                   ("Hapus", () => { if (b.Key != "EDIT") { buttons.RemoveAt(index); index = 0; } }));
            Row(2, ("<<", () => SetKey(-10)), ("<", () => SetKey(-1)), (Mods.Contains(main) ? "?" : main, () => { }),
                   (">", () => SetKey(1)), (">>", () => SetKey(10)));
            Row(3, Modifier("Shift", Mods[0]), Modifier("Ctrl", Mods[1]), Modifier("Alt", Mods[2]));
            Row(4, ("Lebar -", () => b.Width = Math.Max(40, b.Width - 8)), ("Lebar +", () => b.Width = Math.Min(400, b.Width + 8)),
                   ("Tinggi -", () => b.Height = Math.Max(40, b.Height - 8)), ("Tinggi +", () => b.Height = Math.Min(400, b.Height + 8)));
            Row(5, ("Bulat -", () => b.Roundness = Math.Max(0, b.Roundness - 4)), ("Bulat +", () => b.Roundness = Math.Min(Math.Min(b.Width, b.Height) / 2, b.Roundness + 4)),
                   ("Pudar", () => b.Opacity = Math.Max(0.2f, b.Opacity - 0.1f)), ("Jelas", () => b.Opacity = Math.Min(1f, b.Opacity + 0.1f)));
            Row(6, ("Pindahkan (tap posisi baru)", () => moving = true));
            return list;
        }

        public override void receiveLeftClick(int x, int y, bool playSound = true)
        {
            if (moving)
            {
                Current.X = Math.Max(0, x - Current.Width / 2);
                Current.Y = Math.Max(0, y - Current.Height / 2);
                moving = false;
                mod.Save();
                return;
            }
            foreach (var (rect, _, action) in Controls())
            {
                if (!rect.Contains(x, y)) continue;
                action();
                mod.Save();
                Game1.playSound("smallSelect");
                return;
            }
            base.receiveLeftClick(x, y, playSound); // tombol X
        }

        public override void draw(SpriteBatch batch)
        {
            if (!moving)
            {
                drawTextureBox(batch, xPositionOnScreen, yPositionOnScreen, width, height, Color.White);
                foreach (var (rect, label, _) in Controls())
                    mod.Draw(batch, rect, label, 8, 1f);
                base.draw(batch);
            }
            // pratinjau tombol terpilih
            mod.Draw(batch, ModEntry.Bounds(Current), Current.Label?.Length > 0 ? Current.Label : Current.Key, Current.Roundness, Current.Opacity);
            drawMouse(batch);
        }
    }
}
