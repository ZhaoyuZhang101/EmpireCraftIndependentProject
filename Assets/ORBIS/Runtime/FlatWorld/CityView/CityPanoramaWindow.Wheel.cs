using UnityEngine;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
#endif

namespace EmpireCraft.UI
{
    internal sealed partial class CityPanoramaWindow
    {
        Vector2 CanvasPoint(Vector2 panelPoint) =>
            stageHost.WorldToLocal(panelPoint)-stageHost.contentRect.min;

        // UI Toolkit can report one notch as one or three lines. Keep
        // fractional wheel motion continuous and cap fast bursts.
        void ScrollCity(float delta,Vector2 panelPoint)
        {
            if(!Ready || disposed || IsCollapsed || float.IsNaN(delta) || float.IsInfinity(delta) ||
                Mathf.Abs(delta)<.00001f)return;
            float magnitude=Mathf.Abs(delta);
            float steps=magnitude<1 ? Mathf.Sqrt(magnitude):Mathf.Clamp(magnitude/3,1,8);
            ZoomCity(-Mathf.Sign(delta)*steps,CanvasPoint(panelPoint));
        }

        void ZoomAtCentre(float steps)
        {
            if(Ready)ZoomCity(steps,stageHost.contentRect.size*.5f);
        }

#if UNITY_EDITOR
        // In Play Mode the Game view can use the wheel for its own display
        // before UIDocument receives it. Listen only on the active Game
        // tab and only handle events whose topmost game hit is our canvas.
        EditorWindow gameView;
        VisualElement gameRoot;
        static readonly System.Type GameType=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        // targetInParent includes the dock tabs, toolbar, zoom, letterboxing
        // and editor DPI. Leave the ordinary runtime handler in charge if
        // a newer Unity version no longer exposes this rectangle.
        static readonly PropertyInfo GameImage=GameType?.GetProperty("targetInParent",
            BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);

        void SetGameWheel(bool active)
        {
            EditorWindow window=null;
            if(active && GameImage?.PropertyType==typeof(Rect) && stageHost.panel!=null)
            {
                var over=EditorWindow.mouseOverWindow;
                var focus=EditorWindow.focusedWindow;
                if(over && over.GetType()==GameType)window=over;
                else if(focus && focus.GetType()==GameType)window=focus;
            }
            var tree=window?window.rootVisualElement.panel?.visualTree:null;
            if(ReferenceEquals(gameView,window) && tree==gameRoot)return;
            gameRoot?.UnregisterCallback<WheelEvent>(OnGameWheel,TrickleDown.TrickleDown);
            gameView=window;
            gameRoot=tree;
            gameRoot?.RegisterCallback<WheelEvent>(OnGameWheel,TrickleDown.TrickleDown);
        }

        void OnGameWheel(WheelEvent evt)
        {
            if(!gameView || !EditorApplication.isPlaying || EditorApplication.isPaused ||
                disposed || IsCollapsed || !Ready || stageHost.panel==null ||
                gameView.rootVisualElement.panel?.visualTree!=gameRoot ||
                !gameView.rootVisualElement.worldBound.Contains(evt.mousePosition) ||
                evt.delta.y==0 || evt.altKey || evt.ctrlKey || evt.commandKey)return;
            var area=(Rect)GameImage.GetValue(gameView);
            if(!area.Contains(evt.mousePosition))return;
            var uv=Rect.PointToNormalized(area,evt.mousePosition);
            var panel=stageHost.panel;
            var point=Rect.NormalizedToPoint(panel.visualTree.worldBound,uv);
            var hit=panel.Pick(point);
            if(hit==null || hit!=stageHost && !stageHost.Contains(hit) ||
                hit==card || card.Contains(hit) || hit==railCard || railCard.Contains(hit))return;
            ScrollCity(evt.delta.y,point);
            // Consume just this event so a forwarded wheel cannot zoom twice.
            if(evt.imguiEvent?.type==EventType.ScrollWheel)evt.imguiEvent.Use();
            evt.StopImmediatePropagation();
        }
#endif
    }
}
