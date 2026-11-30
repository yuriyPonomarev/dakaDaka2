using System.Collections.Generic;
using Emberdelve.Core;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Combat reactions for presentation (<see cref="ICombatReactionSource"/>). The lockouts themselves are the "until" stamps in
    /// LocalCombatAuthority.Swings (they decide what an entity may do); this only remembers WHEN each one started and which block
    /// strength it was, so a HUD or an arm pose can show the reaction and how much of it is left. Nothing here is read by a rule.
    /// </summary>
    public sealed partial class LocalCombatAuthority : ICombatReactionSource
    {
        private struct ReactionStamp
        {
            public CombatReactionKind Kind;
            public float Start;
            public float Until;
        }

        private sealed class ReactionTrack
        {
            public ReactionStamp Block;
            public ReactionStamp Deflected;
            public ReactionStamp GuardBroken;
        }

        private readonly Dictionary<int, ReactionTrack> _reactions = new Dictionary<int, ReactionTrack>();
        private readonly List<int> _reactionPruneBuffer = new List<int>(4);

        /// <summary>Entries in the reaction memory (observability for gates).</summary>
        internal int ReactionEntryCount => _reactions.Count;

        /// <summary>Called at the moment a lockout stamp is written, with the same start and end.</summary>
        private void NoteReaction(int combatId, CombatReactionKind kind, float start, float until)
        {
            if (kind == CombatReactionKind.None || !(until > start)) return;
            if (!_reactions.TryGetValue(combatId, out ReactionTrack track))
            {
                track = new ReactionTrack();
                _reactions[combatId] = track;
            }

            var stamp = new ReactionStamp { Kind = kind, Start = start, Until = until };
            switch (kind)
            {
                case CombatReactionKind.Deflected: track.Deflected = stamp; break;
                case CombatReactionKind.GuardBroken: track.GuardBroken = stamp; break;
                default: track.Block = stamp; break;
            }
        }

        public bool TryGetCombatReaction(int combatId, out CombatReactionState state)
        {
            state = CombatReactionState.None;
            if (!_reactions.TryGetValue(combatId, out ReactionTrack track)) return false;

            // The lockout maps stay the truth: a reaction is shown only while its own lockout still runs.
            float now = Now;
            CombatReactionState broken = Live(track.GuardBroken, GuardStaggerRemaining(combatId), now);
            CombatReactionState deflected = Live(track.Deflected, DeflectedRemaining(combatId), now);
            CombatReactionState block = Live(track.Block, BlockReactionRemaining(combatId), now);
            state = CombatReactionRules.Pick(broken, deflected, block);
            return state.IsActive;
        }

        private static CombatReactionState Live(in ReactionStamp stamp, float lockoutRemaining, float now)
        {
            if (stamp.Kind == CombatReactionKind.None || lockoutRemaining <= 0f || now >= stamp.Until) return CombatReactionState.None;
            return new CombatReactionState(stamp.Kind, stamp.Until - now, stamp.Until - stamp.Start);
        }

        /// <summary>Drops reactions that are over and those of entities that left the registry (called with the swing-side pruning).</summary>
        private void PruneReactions()
        {
            if (_reactions.Count == 0) return;
            float now = Now;
            _reactionPruneBuffer.Clear();
            foreach (KeyValuePair<int, ReactionTrack> pair in _reactions)
            {
                ReactionTrack t = pair.Value;
                bool over = now >= t.Block.Until && now >= t.Deflected.Until && now >= t.GuardBroken.Until;
                if (over || !CombatRegistry.TryGet(pair.Key, out ICombatEntity entity) || entity.IsDead) _reactionPruneBuffer.Add(pair.Key);
            }

            for (int i = 0; i < _reactionPruneBuffer.Count; i++) _reactions.Remove(_reactionPruneBuffer[i]);
        }
    }
}
