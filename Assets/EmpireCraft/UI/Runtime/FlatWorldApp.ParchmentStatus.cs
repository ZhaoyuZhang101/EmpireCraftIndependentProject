using System;
using System.Text;
using EmpireCraft.Core;
using EmpireCraft.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace Orbis.Flat
{
    public sealed partial class FlatWorldApp
    {
        readonly ParchmentBorderStates parchmentStates = new();
        Texture2D parchmentStateTexture;
        byte[] parchmentStatePixels;
        int parchmentStateWidth;
        Label parchmentStateLegend;
        ParchmentBorderState legendStates;
        ParchmentLevel legendLevel;
        static readonly int ParchmentStatesId = Shader.PropertyToID("_ParchmentStates");
        static readonly int ParchmentStateWidthId = Shader.PropertyToID("_ParchmentStateWidth");

        void InitParchmentStatusLegend()
        {
            parchmentStateLegend = Hud.Text("", "ec-parchment-note");
            parchmentStateLegend.name = "ecParchmentStatusLegend";
            parchmentStateLegend.AddToClassList("ec-hidden");
            parchmentLevels.Add(parchmentStateLegend);
        }

        void SyncParchmentStatus()
        {
            var selection = parchmentTheme == ParchmentTheme.Political && parchmentVisible && isActiveAndEnabled &&
                (parchmentLevel == ParchmentLevel.Domains || parchmentLevel == ParchmentLevel.Realms || parchmentLevel == ParchmentLevel.Cities)
                ? parchmentSelected : null;
            var source = selection != null ? parchmentIndex : null;
            bool moving = source != null && navigation && (navigation.IsPointerDragging || navigation.IsZoomMoving);
            if (!parchmentStates.Poll(source, selection, Time.unscaledTime, moving, out bool changed))
            {
                if (source != parchmentStates.Source)
                {
                    SetParchmentStateWidth(0);
                    SyncParchmentStatusLegend(0);
                }
                return;
            }
            SyncParchmentStatusLegend(parchmentStates.Present);
            if (parchmentStates.Present == 0) { SetParchmentStateWidth(0); return; }
            if (!changed && parchmentStateTexture)
            {
                SetParchmentStateWidth(parchmentStateTexture.width);
                return;
            }

            var entries = parchmentStates.Entries;
            int width = Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Sqrt(entries.Length)));
            int height = (entries.Length + width - 1) / width;
            if (!parchmentStateTexture || parchmentStateTexture.width != width || parchmentStateTexture.height != height)
            {
                if (parchmentStateTexture) Destroy(parchmentStateTexture);
                parchmentStatePixels = new byte[width * height];
                parchmentStateTexture = new Texture2D(width, height, TextureFormat.R8, false, true)
                {
                    name = "Parchment political status by region", filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp, anisoLevel = 0
                };
            }
            Array.Copy(entries, parchmentStatePixels, entries.Length);
            parchmentStateTexture.SetPixelData(parchmentStatePixels, 0);
            parchmentStateTexture.Apply(false, false);
            Shader.SetGlobalTexture(ParchmentStatesId, parchmentStateTexture);
            SetParchmentStateWidth(width);
        }

        void SetParchmentStateWidth(int width)
        {
            if (parchmentStateWidth == width) return;
            parchmentStateWidth = width;
            Shader.SetGlobalFloat(ParchmentStateWidthId, width);
        }

        void SyncParchmentStatusLegend(ParchmentBorderState states)
        {
            if (parchmentStateLegend == null || (legendStates == states && legendLevel == parchmentLevel)) return;
            legendStates = states;
            legendLevel = parchmentLevel;
            parchmentStateLegend.EnableInClassList("ec-hidden", states == 0);
            hudLegend.EnableInClassList("ec-parchment-has-status", states != 0);
            if (states == 0) return;
            var text = new StringBuilder("边线");
            bool domain = parchmentLevel == ParchmentLevel.Domains;
            Add(ParchmentBorderState.Enemy, domain ? "朱红粗线·成员交战" : "朱红粗线·交战");
            Add(ParchmentBorderState.Ally, domain ? "青绿双线·成员结盟" : "青绿双线·同盟");
            Add(ParchmentBorderState.Fealty, "靛蓝细线·直属宗藩");
            bool city = parchmentLevel == ParchmentLevel.Cities;
            Add(ParchmentBorderState.Disaster, city ? "赭线·受灾城" : "赭线·辖内有灾");
            Add(ParchmentBorderState.Plague, city ? "紫线·染疫城" : "紫线·辖内有疫");
            parchmentStateLegend.text = text.ToString();
            void Add(ParchmentBorderState state, string caption)
            {
                if ((states & state) != 0) text.Append('　').Append(caption);
            }
        }

        void ReleaseParchmentStatus()
        {
            parchmentStates.Poll(null, null, 0, false, out _);
            SetParchmentStateWidth(0);
            SyncParchmentStatusLegend(0);
            if (parchmentStateTexture)
            {
                Shader.SetGlobalTexture(ParchmentStatesId, null);
                Destroy(parchmentStateTexture);
                parchmentStateTexture = null;
            }
            parchmentStatePixels = null;
        }
    }
}
