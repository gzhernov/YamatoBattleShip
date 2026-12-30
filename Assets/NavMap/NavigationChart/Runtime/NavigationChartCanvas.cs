using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BattleShip.Navigation
{
    internal sealed class ChartLabelStyle
    {
        public int FontSize = 12;
        public TextAnchor Alignment = TextAnchor.MiddleLeft;
        public bool WordWrap;
        public Color TextColor = Color.white;

        public ChartLabelStyle() { }

        public ChartLabelStyle(ChartLabelStyle source)
        {
            FontSize = source.FontSize;
            Alignment = source.Alignment;
            WordWrap = source.WordWrap;
            TextColor = source.TextColor;
        }
    }

    // Координаты инструментов отсчитываются от левого верхнего угла карты.
    // Элементы Canvas переиспользуются между кадрами и обрезаются областью карты.
    internal sealed class NavigationChartCanvas : IDisposable
    {
        private readonly RectTransform root;
        private readonly Font font;
        private readonly List<RawImage> images = new List<RawImage>();
        private readonly List<Text> labels = new List<Text>();
        private int imageCount, labelCount, siblingIndex;

        public NavigationChartCanvas(RectTransform viewport)
        {
            root = new GameObject("Chart Graphics", typeof(RectTransform)).GetComponent<RectTransform>();
            root.gameObject.layer = viewport.gameObject.layer;
            root.SetParent(viewport, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public void Begin()
        {
            imageCount = labelCount = siblingIndex = 0;
            ChartDrawing.Begin(this);
        }

        public void End()
        {
            ChartDrawing.End();
            for (int index = imageCount; index < images.Count; index++)
                images[index].gameObject.SetActive(false);
            for (int index = labelCount; index < labels.Count; index++)
                labels[index].gameObject.SetActive(false);
        }

        public void Clear()
        {
            Begin();
            End();
        }

        public void Dispose()
        {
            if (root != null)
            {
                root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(root.gameObject);
            }
        }

        internal void DrawTexture(Rect area, Texture texture, Rect uv)
        {
            if (texture == null || area.width <= 0 || area.height <= 0)
                return;
            if (imageCount == images.Count)
                images.Add(Create<RawImage>("Chart Image"));
            RawImage image = images[imageCount++];
            Place(image.rectTransform, area);
            image.texture = texture;
            image.uvRect = uv;
            image.color = ChartDrawing.Color;
        }

        internal void DrawLabel(Rect area, string value, ChartLabelStyle style)
        {
            if (area.width <= 0 || area.height <= 0)
                return;
            if (labelCount == labels.Count)
                labels.Add(Create<Text>("Chart Label"));
            Text label = labels[labelCount++];
            Place(label.rectTransform, area);
            label.font = font;
            label.fontSize = style.FontSize;
            label.alignment = style.Alignment;
            label.horizontalOverflow = style.WordWrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.color = style.TextColor * ChartDrawing.Color;
            label.text = value;
        }

        private T Create<T>(string name) where T : Graphic
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(T));
            item.layer = root.gameObject.layer;
            item.transform.SetParent(root, false);
            T graphic = item.GetComponent<T>();
            graphic.raycastTarget = false;
            if (graphic is Text label)
                label.supportRichText = false;
            return graphic;
        }

        private void Place(RectTransform transform, Rect area)
        {
            Vector3 center = ChartDrawing.Matrix.MultiplyPoint3x4(area.center);
            Vector3 right = ChartDrawing.Matrix.MultiplyVector(Vector3.right);
            float angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
            transform.anchorMin = transform.anchorMax = new Vector2(0, 1);
            transform.pivot = new Vector2(0.5f, 0.5f);
            transform.anchoredPosition = new Vector2(center.x, -center.y);
            transform.sizeDelta = area.size;
            transform.localRotation = Quaternion.Euler(0, 0, -angle);
            if (transform.GetSiblingIndex() != siblingIndex)
                transform.SetSiblingIndex(siblingIndex);
            siblingIndex++;
            transform.gameObject.SetActive(true);
        }
    }

    internal static class ChartDrawing
    {
        private static NavigationChartCanvas target;
        public static Color Color { get; set; }
        public static Matrix4x4 Matrix { get; set; }

        internal static void Begin(NavigationChartCanvas canvas)
        {
            target = canvas;
            Color = UnityEngine.Color.white;
            Matrix = Matrix4x4.identity;
        }

        internal static void End() => target = null;

        public static void DrawTexture(Rect area, Texture texture,
            ScaleMode scaleMode = ScaleMode.StretchToFill, bool alphaBlend = true) =>
            target.DrawTexture(area, texture, new Rect(0, 0, 1, 1));

        public static void DrawTextureWithTexCoords(Rect area, Texture texture, Rect uv, bool alphaBlend = true) =>
            target.DrawTexture(area, texture, uv);

        public static void Label(Rect area, string value, ChartLabelStyle style) =>
            target.DrawLabel(area, value, style);

        public static void RotateAroundPivot(float angle, Vector2 pivot)
        {
            Matrix *= Matrix4x4.Translate(pivot)
                * Matrix4x4.Rotate(Quaternion.Euler(0, 0, angle))
                * Matrix4x4.Translate(-pivot);
        }
    }
}
