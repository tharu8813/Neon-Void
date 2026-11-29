using NeonVoid.Combat.Skills;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    public static class SkillRangePreview
    {
        public static VisualElement Create(in SkillShape shape)
        {
            var outline = SkillPresentation.Outline(shape);
            var kind = shape.Kind;
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList("skill-row__range");
            element.generateVisualContent += ctx =>
            {
                var painter = ctx.painter2D;
                var center = element.contentRect.center;
                float radius = Mathf.Min(element.contentRect.width, element.contentRect.height) * 0.42f;
                if (radius <= 0f) return;
                Color accent = kind == SkillEffectKind.Teleport ? new Color(0.72f,0.52f,1f) :
                    kind == SkillEffectKind.SelfHeal ? new Color(0.48f,1f,0.68f) : new Color(0.38f,0.85f,0.96f);
                painter.strokeColor = accent;
                painter.lineWidth = 1.5f;
                if (outline.Length > 0)
                {
                    painter.BeginPath();
                    painter.MoveTo(center + outline[0] * radius);
                    for (int i=1;i<outline.Length;i++) painter.LineTo(center + outline[i] * radius);
                    painter.ClosePath();
                    if (kind == SkillEffectKind.ConeDamage || kind == SkillEffectKind.PersistentField)
                    {
                        painter.fillColor = new Color(accent.r,accent.g,accent.b,0.16f);
                        painter.Fill();
                    }
                    painter.Stroke();
                }
                // Always mark the caster. Self skills intentionally do not imply an AoE.
                painter.BeginPath();
                painter.MoveTo(center + new Vector2(0,-5));
                painter.LineTo(center + new Vector2(5,0));
                painter.LineTo(center + new Vector2(0,5));
                painter.LineTo(center + new Vector2(-5,0));
                painter.ClosePath();
                painter.fillColor=accent;
                painter.Fill();
            };
            return element;
        }
    }
}
