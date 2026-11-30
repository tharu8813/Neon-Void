using System;
using System.Text;

namespace NeonVoid.Combat.Proc
{
    /// <summary>One step of causality: an effect that fired at a target.</summary>
    public readonly struct ProcChainLink : IEquatable<ProcChainLink>
    {
        public readonly int EffectId;
        public readonly int TargetActorId;

        public ProcChainLink(int effectId, int targetActorId)
        {
            EffectId = effectId;
            TargetActorId = targetActorId;
        }

        public bool Equals(ProcChainLink other) =>
            EffectId == other.EffectId && TargetActorId == other.TargetActorId;

        public override bool Equals(object obj) => obj is ProcChainLink other && Equals(other);

        public override int GetHashCode() => unchecked(EffectId * 397) ^ TargetActorId;

        public override string ToString() => $"{EffectId}@{TargetActorId}";
    }

    /// <summary>
    /// The causal ancestry of a triggered effect: which effects fired, at which targets, to
    /// reach this point. This is the <c>chainPath</c> that docs/02 section 6 requires on every
    /// proc event.
    /// <para>
    /// Immutable ancestry nodes share only their immutable parent. Appending allocates one
    /// node, not a copied array. Independent branches cannot mutate one another's history.
    /// The diagnostic string is cached on demand; it is not built during ordinary rule checks.
    /// </para>
    /// </summary>
    public sealed class ProcChainPath
    {
        public static readonly ProcChainPath Root = new ProcChainPath(null, default);

        private readonly ProcChainPath _parent;
        private readonly ProcChainLink _link;
        private string _diagnostic;

        private ProcChainPath(ProcChainPath parent, ProcChainLink link)
        {
            _parent = parent;
            _link = link;
            Depth = parent == null ? 0 : parent.Depth + 1;
        }

        public int Depth { get; }
        public ProcChainLink? CausalParent => Depth == 0 ? (ProcChainLink?)null : _link;

        public ProcChainPath Append(int effectId, int targetActorId) =>
            new ProcChainPath(this, new ProcChainLink(effectId, targetActorId));

        public bool ContainsEffect(int effectId)
        {
            for (var node = this; node._parent != null; node = node._parent)
                if (node._link.EffectId == effectId) return true;
            return false;
        }

        public bool ContainsEffectOnTarget(int effectId, int targetActorId)
        {
            for (var node = this; node._parent != null; node = node._parent)
                if (node._link.EffectId == effectId && node._link.TargetActorId == targetActorId)
                    return true;
            return false;
        }

        public int CountEffect(int effectId)
        {
            int count = 0;
            for (var node = this; node._parent != null; node = node._parent)
                if (node._link.EffectId == effectId) count++;
            return count;
        }

        public override string ToString()
        {
            if (Depth == 0) return "(root)";
            if (_diagnostic != null) return _diagnostic;
            // Diagnostics only. Iterative traversal avoids recursion for externally built paths.
            var links = new ProcChainLink[Depth];
            var node = this;
            for (int i = Depth - 1; i >= 0; i--, node = node._parent)
                links[i] = node._link;
            var text = new StringBuilder();
            for (int i = 0; i < links.Length; i++)
            {
                if (i > 0) text.Append(" -> ");
                text.Append(links[i].ToString());
            }
            return _diagnostic = text.ToString();
        }
    }
}
