using UnityEngine;

namespace RealKills
{
    public sealed class BrainSettings : MonoBehaviour, Messages.IUse
    {
        internal static bool Active { get; private set; } = true;
        static BrainSettings open;
        static Sprite icon;
        Rect panel = new Rect(60, 100, 335, 145);

        internal static void Register()
        {
            if (!icon) icon = MakeIcon();
            ModAPI.Register(new SpawnableModification
            {
                OriginalItem = ModAPI.FindSpawnable("Brick"),
                NameOverride = "Real Kills - Brain",
                DescriptionOverride = "Мозг внутри головы. Создайте панель или активируйте её, чтобы открыть настройки.",
                CategoryOverride = ModAPI.FindCategory("Machinery"),
                ThumbnailOverride = icon,
                AfterSpawn = item =>
                {
                    var settings = item.GetComponent<BrainSettings>();
                    if (!settings) settings = item.AddComponent<BrainSettings>();
                    settings.Show();
                }
            });
        }

        static Sprite MakeIcon()
        {
            string[] rows = {
                "....................",
                "....##########......",
                "...#llplpllppp##....",
                "..#lpppdpppdlplp#...",
                ".#lpdppddplppdppp#..",
                ".#plpddpppdppppddp#.",
                ".#ppdplppddppddplp#.",
                "..#dpplpdppddppppd#.",
                "...####ddpdddppdd#..",
                ".......#pd#######...",
                "........#pd#........",
                ".........##........."
            };
            int width = rows[0].Length, height = rows.Length;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                char code = rows[y][x];
                texture.SetPixel(x, height - 1 - y, code == 'l' ? new Color32(255, 190, 166, 255) :
                    code == 'p' ? new Color32(223, 114, 125, 255) :
                    code == 'd' ? new Color32(157, 59, 83, 255) :
                    code == '#' ? new Color32(84, 37, 54, 255) : new Color32(0, 0, 0, 0));
            }
            texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f),
                35f, 0, SpriteMeshType.FullRect);
        }

        void Start()
        {
            var sr = GetComponent<SpriteRenderer>();
            if (!sr || !sr.sprite) return;
            Vector2 size = sr.sprite.bounds.size;
            var display = new GameObject("Brain display");
            display.transform.SetParent(transform, false);
            display.transform.localPosition = sr.sprite.bounds.center;
            float scale = .9f * Mathf.Min(size.x / icon.bounds.size.x, size.y / icon.bounds.size.y);
            display.transform.localScale = Vector3.one * scale;
            var face = display.AddComponent<SpriteRenderer>();
            face.sprite = icon;
            face.sortingLayerID = sr.sortingLayerID;
            face.sortingOrder = sr.sortingOrder + 1;
            sr.color = new Color32(54, 44, 58, 255);
        }

        public void Use(ActivationPropagation activation) { Show(); }

        void Show()
        {
            open = this;
            panel.center = new Vector2(Screen.width * .5f, Screen.height * .5f);
        }

        void OnDisable() { if (open == this) open = null; }

        void OnGUI()
        {
            if (open != this) return;
            panel = GUI.Window(GetInstanceID(), panel, Draw, "Real Kills");
        }

        void Draw(int id)
        {
            bool next = GUI.Toggle(new Rect(20, 35, 295, 26), Active, " Мозг внутри головы");
            GUI.Label(new Rect(20, 65, 300, 25), "Для всех людей на карте и новых персонажей");
            if (next != Active)
            {
                Active = next;
                foreach (var target in Object.FindObjectsOfType<Head>()) target.SyncBrain();
            }
            if (GUI.Button(new Rect(200, 101, 115, 28), "Закрыть")) open = null;
            GUI.DragWindow(new Rect(0, 0, panel.width, 28));
        }
    }
}
