using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>전장 밖 화면의 글꼴, 색, 문양과 그림을 기존 관측소 UI에 적용한다.</summary>
    internal static class MenuUiArt
    {
        internal static readonly Color32 Gold = new(239, 208, 150, 255);
        internal static readonly Color32 Text = new(246, 236, 215, 255);
        internal static readonly Color32 Muted = new(178, 178, 174, 255);
        internal static readonly Color32 Teal = new(156, 228, 212, 255);
        internal static readonly Color32 Surface = new(9, 16, 22, 240);
        internal static readonly Color32 Raised = new(21, 29, 34, 247);
        internal static readonly Color32 Rule = new(132, 114, 80, 255);
        private const string ResourcePath = "UI/Celestial/";
        private const string TitleOrbitName = "Title orbit elements";
        private static readonly (string Element, Vector2 Position)[] TitleOrbits =
        {
            ("water", new Vector2(.692f, .853f)), ("fire", new Vector2(.833f, .735f)),
            ("earth", new Vector2(.879f, .46f)), ("lightning", new Vector2(.803f, .238f)),
            ("wind", new Vector2(.653f, .197f)), ("smoke", new Vector2(.52f, .408f)),
            ("ice", new Vector2(.557f, .675f))
        };
        private static TMP_FontAsset typeface;
        private static Font sourceTypeface;

        internal static ObservatoryUi Skin(ObservatoryUi original)
        {
            Font source = original.Art.MenuTypeface;
            if (source != null && (typeface == null || sourceTypeface != source))
            {
                sourceTypeface = source;
                typeface = TMP_FontAsset.CreateFontAsset(source);
                if (typeface != null)
                    typeface.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { original.Font };
            }
            return new ObservatoryUi(source != null && typeface != null ? typeface : original.Font, original)
            {
                MenuCue = original.MenuCue,
                MenuPresentation = true
            };
        }

        internal static void Frame(RectTransform panel, bool dialog = false)
        {
            if (!panel.TryGetComponent(out UnityEngine.UI.Image surface)) return;
            surface.color = dialog ? new Color32(13, 16, 19, 255) : Surface;
            if (surface is LegionUiFrame frame)
                frame.Style(dialog ? 11 : 5, 1f, Gold);
        }

        internal static void Style(UnityEngine.UI.Button button, bool selected = false, bool primary = false)
        {
            if (button.targetGraphic is not LegionUiFrame frame) return;
            frame.color = primary ? new Color32(67, 52, 34, 255) :
                selected ? new Color32(17, 55, 58, 255) : Raised;
            frame.Style(primary ? 9 : 5, primary ? 1.45f : 1f, primary ? Gold : selected ? Teal : Rule);
            if (button.GetComponentInChildren<TMP_Text>(true) is TMP_Text label)
                label.color = primary ? Gold : selected ? Teal : Text;
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = selected ? new Color32(225, 255, 252, 255) : new Color32(255, 243, 220, 255);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color32(206, 193, 176, 255);
            colors.disabledColor = new Color32(132, 133, 132, 215);
            button.colors = colors;
        }

        internal static Sprite Emblem(string id) => Resources.Load<Sprite>($"MapTestHud/Emblems/{id}");

        internal static Sprite Medallion(ObservatoryUi ui, string id) =>
            Resources.Load<Sprite>($"MapTestHud/TrainingEmblems/{id}") ?? ui.Art.Element(id);

        internal static void Crest(ObservatoryUi ui, Transform parent, float x, float y, float width, float height, string id = "water")
        {
            var crest = ui.Icon(parent, "Celestial crest", Emblem(id), x, y, width, height).rectTransform;
            crest.pivot = Vector2.one * .5f;
            crest.anchoredPosition = new Vector2(x + width * .5f, -y - height * .5f);
        }

        internal static void ApplyBackdrop(RawImage image, string art = "Nebula")
        {
            if (image == null) return;
            Texture2D picture = Resources.Load<Texture2D>(ResourcePath + art);
            if (picture == null)
            {
                picture = Resources.Load<LegionUiArt>(LegionUiArt.ResourcePath).Backdrop;
                image.color = new Color(.24f, .32f, .40f);
            }
            else image.color = Color.white;
            image.texture = picture;
            Transform elements = image.transform.Find(TitleOrbitName);
            if (elements != null) elements.gameObject.SetActive(art == "Title");
            if (picture == null) return;
            if (!image.TryGetComponent(out AspectRatioFitter fit)) fit = image.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = (float)picture.width / picture.height;
        }

        internal static void BuildTitleOrbits(RawImage backdrop, ObservatoryUi ui)
        {
            if (backdrop == null) return;
            var orbit = ObservatoryUi.Rect(backdrop.transform, TitleOrbitName, 0, 0, 0, 0);
            ObservatoryUi.Fill(orbit);
            foreach (var (element, position) in TitleOrbits)
            {
                var icon = ui.Icon(orbit, element, Medallion(ui, element), 0, 0, 50, 50).rectTransform;
                ObservatoryUi.Place(icon, position, Vector2.zero, new Vector2(50, 50));
                icon.pivot = Vector2.one * .5f;
                icon.anchoredPosition = Vector2.zero;
            }
        }

        internal static void Orbits(RectTransform parent)
        {
            var rect = ObservatoryUi.Rect(parent, "Orbital engraving", 0, 0, 0, 0);
            ObservatoryUi.Fill(rect);
            var orbit = rect.gameObject.AddComponent<MenuOrbitGraphic>();
            orbit.color = new Color32(206, 169, 110, 164);
            orbit.raycastTarget = false;
        }

        internal static void Planet(RectTransform parent, string element)
        {
            Texture2D atlas = Resources.Load<Texture2D>(ResourcePath + "Planets");
            if (atlas == null) return;
            int index = element switch
            {
                "earth" => 0, "ice" => 1, "fire" => 2, "smoke" => 3,
                "water" => 4, "wind" => 5, "lightning" => 6, _ => 7
            };
            var rect = ObservatoryUi.Rect(parent, "Completed planet", 0, 0, 0, 0);
            ObservatoryUi.Fill(rect);
            rect.pivot = Vector2.one * .5f;
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = atlas;
            image.uvRect = new Rect((index % 4) * .25f, index < 4 ? .5f : 0f, .25f, .5f);
            image.raycastTarget = false;
            // 셰이더가 검은 아틀라스 바탕을 가려 뒤쪽 성운을 드러낸다.
            image.material = Resources.Load<Material>(ResourcePath + "PlanetBlend");
            var fit = rect.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = atlas.width * .25f / (atlas.height * .5f);
        }
    }
}
