using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace EmpireCraft.UI
{
    // Apply the first input immediately; multiple pointer samples in a frame share one pending view.
    internal sealed class MapGestureRedraw
    {
        readonly Action draw;
        readonly IVisualElementScheduledItem next;
        int lastFrame = -1;
        bool pending;

        public MapGestureRedraw(VisualElement root, Action draw)
        {
            this.draw = draw;
            next = root.schedule.Execute(Tick);
            next.Pause();
        }

        public void Request()
        {
            if (lastFrame != Time.frameCount)
            {
                pending = true;
                Flush();
            }
            else if (!pending)
            {
                pending = true;
                next.ExecuteLater(0);
            }
        }

        void Tick()
        {
            if (!pending) return;
            if (lastFrame == Time.frameCount) next.ExecuteLater(1);
            else Flush();
        }

        public void Flush()
        {
            if (!pending) return;
            Cancel();
            lastFrame = Time.frameCount;
            draw();
        }

        public void Cancel()
        {
            pending = false;
            next.Pause();
        }
    }
}
