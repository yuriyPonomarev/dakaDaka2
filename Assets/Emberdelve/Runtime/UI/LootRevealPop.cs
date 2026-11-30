using UnityEngine;
using UnityEngine.UI;

namespace Emberdelve.UI
{
    /// <summary>
    /// The moment a searched item is found in the loot window: the item pops in (small, overshoots, settles) and a flash in its
    /// rarity colour fades over it. Presentation only, on unscaled time.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LootRevealPop : MonoBehaviour
    {
        public const float PopSeconds = 0.24f;
        public const float FlashSeconds = 0.45f;

        private Image _flash;
        private float _startedAt;
        private Color _color;

        public static LootRevealPop Play(RectTransform item, Color rarityColor) => Play(item, rarityColor, Time.unscaledTime);

        /// <summary>Starts (or, for a redrawn item, carries on) the pop that began at <paramref name="startedAt"/> (unscaled time).</summary>
        public static LootRevealPop Play(RectTransform item, Color rarityColor, float startedAt)
        {
            if (item == null) return null;
            LootRevealPop pop = item.gameObject.AddComponent<LootRevealPop>();
            pop._color = rarityColor;
            pop._startedAt = startedAt;
            var flash = new GameObject("RevealFlash", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)flash.transform;
            rect.SetParent(item, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-3f, -3f); rect.offsetMax = new Vector2(3f, 3f);
            pop._flash = flash.GetComponent<Image>();
            pop._flash.raycastTarget = false;
            pop.Apply(Time.unscaledTime - startedAt);
            return pop;
        }

        private void Update()
        {
            float t = Time.unscaledTime - _startedAt;
            Apply(t);
            if (t >= Mathf.Max(PopSeconds, FlashSeconds))
            {
                if (_flash != null) Destroy(_flash.gameObject);
                transform.localScale = Vector3.one;
                Destroy(this);
            }
        }

        private void Apply(float t)
        {
            float p = Mathf.Clamp01(t / PopSeconds);
            // 0.6 -> 1.08 -> 1: an ease-out with a small overshoot.
            float scale = p < 0.7f ? Mathf.Lerp(0.6f, 1.08f, Mathf.SmoothStep(0f, 1f, p / 0.7f))
                                   : Mathf.Lerp(1.08f, 1f, (p - 0.7f) / 0.3f);
            transform.localScale = Vector3.one * scale;
            if (_flash != null)
            {
                float f = 1f - Mathf.Clamp01(t / FlashSeconds);
                _flash.color = new Color(_color.r, _color.g, _color.b, 0.75f * f * f);
            }
        }
    }
}
