using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Use the picker's ownership raster directly so even separated islands light up together.
    // The overlay repaints on a country or viewport change without uploading the base map.
    internal sealed class MapRegionHighlight : VisualElement
    {
        readonly int[] ownership;
        readonly int width, height;
        readonly List<Rect> spans = new List<Rect>();
        int key = -1;

        public MapRegionHighlight(int[] ownership, int width, int height)
        {
            this.ownership = ownership;
            this.width = width;
            this.height = height;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0;
            generateVisualContent += Draw;
        }

        public void SetKey(int value)
        {
            if (key == value) return;
            key = value;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            if (key < 0) return;
            spans.Clear();
            float dx = contentRect.width / width, dy = contentRect.height / height;
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width;)
                {
                    if (ownership[row + x] != key) { x++; continue; }
                    int start = x++;
                    while (x < width && ownership[row + x] == key) x++;
                    spans.Add(Rect.MinMaxRect(start * dx, (height - 1 - y) * dy, x * dx, (height - y) * dy));
                }
            }

            // UI Toolkit mesh indices are 16-bit.
            for (int start = 0; start < spans.Count; start += 16000)
            {
                int count = Mathf.Min(16000, spans.Count - start);
                var mesh = context.Allocate(count * 4, count * 6);
                var vertex = new Vertex { tint = new Color32(255, 250, 232, 85) };
                for (int i = 0; i < count; i++)
                {
                    var r = spans[start + i];
                    vertex.position = new Vector3(r.xMin, r.yMin, Vertex.nearZ); mesh.SetNextVertex(vertex);
                    vertex.position = new Vector3(r.xMax, r.yMin, Vertex.nearZ); mesh.SetNextVertex(vertex);
                    vertex.position = new Vector3(r.xMax, r.yMax, Vertex.nearZ); mesh.SetNextVertex(vertex);
                    vertex.position = new Vector3(r.xMin, r.yMax, Vertex.nearZ); mesh.SetNextVertex(vertex);
                    int v = i * 4;
                    mesh.SetNextIndex((ushort)v); mesh.SetNextIndex((ushort)(v + 1)); mesh.SetNextIndex((ushort)(v + 2));
                    mesh.SetNextIndex((ushort)v); mesh.SetNextIndex((ushort)(v + 2)); mesh.SetNextIndex((ushort)(v + 3));
                }
            }
        }
    }
}
