using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.HotUpdate.Client
{
    internal sealed class HudPressButton : Button
    {
        internal static readonly Color BlueHover = new Color(.47f, .78f, 1f, .30f);
        internal static readonly Color GreenHover = new Color(.38f, 1f, .68f, .30f);
        internal static readonly Color RedHover = new Color(1f, .51f, .54f, .33f);
        internal static readonly Color GoldHover = new Color(1f, .95f, .61f, .36f);
        private const float PressDuration = .11f;
        private float pressedUntil;
        private bool pendingRelease;
        private bool pointerInside;
        private HudHoverFill hoverFill;
        private Color hoverTint = BlueHover;
        private Vector2 hoverSpriteShape;

        internal void SetHoverTint(Color tint)
        {
            hoverTint = tint;
            if (hoverFill != null)
            {
                hoverFill.color = tint;
            }
        }

        internal void SetHoverSpriteShape(float inset, float radius)
        {
            hoverSpriteShape = new Vector2(inset, radius);
            hoverFill?.SetVerticesDirty();
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            pointerInside = true;
            base.OnPointerEnter(eventData);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            pointerInside = false;
            base.OnPointerExit(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (state == SelectionState.Pressed && !instant)
            {
                pressedUntil = Time.unscaledTime + PressDuration;
                pendingRelease = false;
                SetHoverVisible(false);
                base.DoStateTransition(state, true);
                return;
            }

            if (!instant && state != SelectionState.Disabled && Time.unscaledTime < pressedUntil)
            {
                pendingRelease = true;
                return;
            }

            pendingRelease = false;
            pressedUntil = 0;
            // Unity prioritizes selection over hover, including after a mouse click.
            if (state == SelectionState.Selected && pointerInside)
            {
                state = SelectionState.Highlighted;
            }

            base.DoStateTransition(state, instant);
            SetHoverVisible(state == SelectionState.Highlighted && pointerInside && isActiveAndEnabled);
        }

        private void SetHoverVisible(bool visible)
        {
            if (visible && hoverFill == null)
            {
                var layer = new GameObject("HoverFill", typeof(RectTransform), typeof(CanvasRenderer));
                var rect = (RectTransform)layer.transform;
                rect.SetParent(transform, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                hoverFill = layer.AddComponent<HudHoverFill>();
                hoverFill.Button = this;
                hoverFill.color = hoverTint;
                hoverFill.raycastTarget = false;
            }

            if (hoverFill != null && hoverFill.enabled != visible)
            {
                hoverFill.enabled = visible;
            }

            if (visible)
            {
                hoverFill.SetVerticesDirty();
            }
        }

        internal Vector2 HoverSpriteShape => hoverSpriteShape;

        private void LateUpdate()
        {
            if (pendingRelease && Time.unscaledTime >= pressedUntil)
            {
                pendingRelease = false;
                pressedUntil = 0;
                DoStateTransition(currentSelectionState, false);
            }
        }

        protected override void OnDisable()
        {
            pendingRelease = false;
            pressedUntil = 0;
            pointerInside = false;
            SetHoverVisible(false);
            base.OnDisable();
        }
    }

    // The translucent fill is composited above the existing sprite. Multiplicative tint can only darken a dark button.
    internal sealed class HudHoverFill : MaskableGraphic
    {
        internal HudPressButton Button { private get; set; }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var graphic = Button != null ? Button.targetGraphic : null;
            if (graphic == null)
            {
                return;
            }

            var rect = graphic.GetPixelAdjustedRect();
            rect.position -= graphic.rectTransform.rect.center - rectTransform.rect.center;
            if (rect.width <= 0 || rect.height <= 0)
            {
                return;
            }

            if (graphic is ExpeditionFrame expedition)
            {
                expedition.PopulateHover(mesh, rect, color);
                return;
            }

            if (!(graphic is Image image) || Button.HoverSpriteShape.y <= 0)
            {
                return;
            }

            float units = image.pixelsPerUnit * image.pixelsPerUnitMultiplier;
            var sourceSize = image.rectTransform.rect.size;
            if (sourceSize.x <= 0 || sourceSize.y <= 0)
            {
                return;
            }

            Vector2 scale = rect.size / sourceSize;
            var sprite = image.overrideSprite;
            if (sprite != null && image.type == Image.Type.Sliced)
            {
                var border = sprite.border;
                scale.x = Mathf.Min(scale.x / units, rect.width / Mathf.Max(1, border.x + border.z));
                scale.y = Mathf.Min(scale.y / units, rect.height / Mathf.Max(1, border.y + border.w));
            }
            else if (sprite != null)
            {
                scale = rect.size / sprite.rect.size;
            }

            Vector2 trim = scale * Button.HoverSpriteShape.x;
            rect = Rect.MinMaxRect(rect.xMin + trim.x, rect.yMin + trim.y, rect.xMax - trim.x, rect.yMax - trim.y);
            if (rect.width <= 0 || rect.height <= 0)
            {
                return;
            }

            const int cornerSteps = 8;
            var radius = Vector2.Min(scale * Button.HoverSpriteShape.y, rect.size * .5f);
            AddRoundedFill(mesh, rect, radius, color, cornerSteps);
        }

        private static void AddRoundedFill(VertexHelper mesh, Rect rect, Vector2 radius, Color32 tint, int cornerSteps)
        {
            var inset = rect.size * .5f - radius;
            mesh.AddVert(rect.center, tint, Vector2.zero);
            for (int corner = 0; corner < 4; corner++)
            {
                float x = corner == 0 || corner == 3 ? inset.x : -inset.x;
                float y = corner < 2 ? inset.y : -inset.y;
                var center = rect.center + new Vector2(x, y);
                for (int step = 0; step <= cornerSteps; step++)
                {
                    float angle = (corner + step / (float)cornerSteps) * Mathf.PI * .5f;
                    var offset = new Vector2(Mathf.Cos(angle) * radius.x, Mathf.Sin(angle) * radius.y);
                    mesh.AddVert(center + offset, tint, Vector2.zero);
                }
            }

            int outlineCount = mesh.currentVertCount - 1;
            for (int index = 0; index < outlineCount; index++)
            {
                mesh.AddTriangle(0, index + 1, (index + 1) % outlineCount + 1);
            }
        }
    }
}
