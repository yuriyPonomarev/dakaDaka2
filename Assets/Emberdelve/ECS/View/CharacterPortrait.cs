using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>A separate cosmetic actor. Its lights and camera only see the portrait layer.</summary>
    public sealed class CharacterPortrait : ICharacterPortrait
    {
        private readonly GameObject _stage;
        private readonly EquippedArmorView _armor;
        private readonly RenderTexture _texture;
        private bool _disposed;

        public CharacterPortrait(GameObject prefab, IArmorSource source, out RenderTexture texture)
        {
            _stage=new GameObject("InventoryPreviewStage"); _stage.transform.position=new Vector3(0,-10000,0);
            var model=Object.Instantiate(prefab,_stage.transform); model.transform.localPosition=Vector3.zero; model.transform.localRotation=Quaternion.Euler(0,15,0);
            foreach(var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=31;
            _armor=model.GetComponent<EquippedArmorView>() ?? model.AddComponent<EquippedArmorView>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (source != null) _armor.Bind(source);
            else
#endif
                _armor.BindModel();
            _armor.Refresh();

            Bounds bounds=new Bounds(model.transform.position+Vector3.up*.9f,new Vector3(1,1.8f,1));

            var cameraObject=new GameObject("PortraitCamera",typeof(Camera)); cameraObject.transform.SetParent(_stage.transform,false);
            var camera=cameraObject.GetComponent<Camera>(); camera.cullingMask=1<<31; camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.035f,.036f,.033f,1); camera.orthographic=true;
            camera.orthographicSize=Mathf.Max(.5f,bounds.extents.y*1.12f); camera.nearClipPlane=.01f; camera.farClipPlane=20;
            camera.transform.position=bounds.center+new Vector3(0,0,4); camera.transform.LookAt(bounds.center);
            _texture=new RenderTexture(352,400,24); _texture.name="InventoryPortrait"; camera.targetTexture=_texture;
            var lamp=new GameObject("PortraitLight",typeof(Light)); lamp.transform.SetParent(_stage.transform,false);
            lamp.transform.localPosition=new Vector3(1,3,2); lamp.transform.LookAt(bounds.center);
            var light=lamp.GetComponent<Light>(); light.type=LightType.Spot; light.range=8; light.spotAngle=85; light.intensity=16; light.cullingMask=1<<31;
            var fill=new GameObject("PortraitFill",typeof(Light)); fill.transform.SetParent(_stage.transform,false);
            fill.transform.localPosition=new Vector3(-1,1.8f,1.5f);
            var fillLight=fill.GetComponent<Light>(); fillLight.type=LightType.Point; fillLight.range=5;
            fillLight.intensity=4; fillLight.color=new Color(.68f,.76f,1f); fillLight.cullingMask=1<<31;
            texture = _texture;
        }

        public void SetVisible(bool visible)
        {
            if (!_disposed && _stage) _stage.SetActive(visible);
        }

        public void SetAppearance(string head, string chest, string legs, string hands, string feet, string back)
        {
            if (!_disposed && _armor) _armor.BindVisualIds(head, chest, legs, hands, feet, back);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void Refresh(IArmorSource source)
        {
            if (_disposed || !_armor) return;
            _armor.Bind(source);
            _armor.Refresh();
        }
#endif

        public void Dispose()
        {
            if (_disposed) return;
            SetVisible(false);
            _disposed = true;
            if (_stage) Object.Destroy(_stage);
            if (_texture)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
        }
    }
}
