using UnityEngine;
using UnityEngine.UI;

namespace Emberdelve.UI
{
    // One canvas per raid, created only for the presenting client.
    public sealed class FloorLoadingScreen : System.IDisposable
    {
        private readonly GameObject root;
        private readonly RawImage art;
        private readonly Text caption;
        private readonly RectTransform progress;
        private readonly Image spark;
        private int floor, stage;
        public bool Visible => root && root.activeSelf;

        public FloorLoadingScreen(Camera camera)
        {
            root = new GameObject("Floor loading",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            bool offscreen = camera.targetTexture || Application.isBatchMode;
            canvas.renderMode = offscreen ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = offscreen ? camera : null;
            canvas.planeDistance = camera.nearClipPlane + .001f;
            canvas.sortingOrder = 30000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600,900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var matte = UiFactory.CreatePanel(root.transform,"Backdrop",new Color(.024f,.018f,.015f));
            UiFactory.Stretch(matte);
            matte.GetComponent<Image>().raycastTarget = true;
            var frame = UiFactory.CreateGroup(matte,"Illustration");
            var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = 16f / 9;
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            art = UiFactory.CreateGroup(frame,"Floor").gameObject.AddComponent<RawImage>();
            art.raycastTarget = false;
            // Keep the entire scene and logo. The source's painted progress
            // strip is replaced by the current network and presentation status.
            art.uvRect = new Rect(0,.1f,1,.9f);
            Place(art.rectTransform,0,.1f,1,1);
            caption = UiFactory.CreateText(frame,"Destination","",24,new Color(1,.85f,.55f));
            Place(caption.rectTransform,.02f,.045f,.98f,.1f);
            var track = UiFactory.CreatePanel(frame,"Track",new Color(.26f,.18f,.09f));
            Place(track,.16f,.028f,.84f,.031f);
            progress = UiFactory.CreatePanel(track,"Progress",new Color(.94f,.57f,.14f));
            spark = UiFactory.CreatePanel(progress,"Ember",new Color(1,.88f,.54f)).GetComponent<Image>();
            var tip = spark.rectTransform;
            tip.anchorMin = tip.anchorMax = new Vector2(1,.5f);
            tip.sizeDelta = new Vector2(9,9);
            tip.anchoredPosition = Vector2.zero;
            tip.localEulerAngles = new Vector3(0,0,45);
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = LayerMask.NameToLayer("UI");
        }

        private static void Place(RectTransform rect,float x,float y,float right,float top)
        {
            rect.anchorMin = new Vector2(x,y);
            rect.anchorMax = new Vector2(right,top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        public void Show(int destination, bool built, bool visible, bool server)
        {
            if (floor != destination)
            {
                floor = destination;
                stage = 0;
                art.texture = Resources.Load<Texture2D>("UI/FloorDescent"+floor);
                art.enabled = art.texture;
            }
            if (!Visible) root.SetActive(true);
            int next = !built ? 1 : !visible ? 2 : !server ? 3 : 4;
            if (stage != next)
            {
                stage = next;
                string status = stage switch
                {
                    1 => "Спуск в подземелье",
                    2 => "Загрузка комнат",
                    3 => "Ожидание отряда",
                    _ => "Вход на этаж"
                };
                caption.text = "ЭТАЖ " + floor + "     ·     " + status;
                Place(progress,0,0,stage * .25f,1);
            }
            spark.canvasRenderer.SetAlpha(.76f + .24f * Mathf.Cos(Time.unscaledTime*6));
        }

        public void Hide() { if (Visible) root.SetActive(false); }
        public void Dispose() { if (root) Object.Destroy(root); }
    }
}
