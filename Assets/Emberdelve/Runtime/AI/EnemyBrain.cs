using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;

namespace Emberdelve.AI
{
    public enum EnemyState { Patrol, Investigate, Chase, Attack, Stunned, Dead, Dormant, Waking }

    /// <summary>What the brain decided. EnemyAgent turns it into movement and an attack intent.</summary>
    public readonly struct BrainOrder
    {
        public readonly Vector3 MoveTo;
        public readonly float Speed;
        public readonly bool RequestAttack;
        public readonly Vector3 FaceTowards;

        public BrainOrder(Vector3 moveTo, float speed, bool requestAttack, Vector3 faceTowards)
        {
            MoveTo = moveTo;
            Speed = Mathf.Max(0f, speed);
            RequestAttack = requestAttack;
            FaceTowards = faceTowards;
        }

        public static BrainOrder Hold(Vector3 self) => new BrainOrder(self, 0f, false, self);
    }

    /// <summary>
    /// Enemy decision making as a plain class: perception, memory, patrol, chase, attack timing.
    /// It never applies damage and never moves a transform, which keeps behaviour easy to reason
    /// about and easy to move server-side later.
    /// </summary>
    public sealed class EnemyBrain
    {
        private readonly EnemyData _data;
        private readonly INavigationProvider _nav;
        private readonly LayerMask _levelMask;
        private readonly Vector3 _home;
        private readonly List<Vector3> _patrolPoints = new List<Vector3>(6);

        public const float WakeSeconds = 1.25f;
        private EnemyState _state = EnemyState.Patrol;
        private float _wakeElapsed;
        private bool _wakePendingAfterStun;
        private Vector3 _lastKnownPosition;
        private float _lastSeenAt = float.NegativeInfinity;
        private float _investigateUntil;
        private int _patrolIndex;
        private Vector3 _patrolTarget;
        private float _attackCooldownLeft;
        private float _windupLeft;
        private bool _windingUp;
        private bool _attackConsumed;
        private Vector3 _telegraphDirection;
        private int _lastHeardTargetId;
        private float _lastHeardAt = float.NegativeInfinity;

        public EnemyBrain(EnemyData data, INavigationProvider nav, Vector3 home, LayerMask levelMask, bool startsDormant = false)
        {
            _data = data;
            _nav = nav;
            _home = home;
            _levelMask = levelMask;
            _lastKnownPosition = home;
            _state = startsDormant ? EnemyState.Dormant : EnemyState.Patrol;
            BuildPatrolPoints();
        }

        /// <summary>
        /// Distance band (x = nearest, y = farthest; 0 = the enemy's own attack range) from which the attack the enemy
        /// is about to make may start. A lunging attack that carries the body forward starts farther out. Read every
        /// tick, because the attack variant can change between attacks.
        /// </summary>
        public System.Func<Vector2> AttackStartBand { get; set; }

        private Vector2 StartBand => AttackStartBand != null ? AttackStartBand() : Vector2.zero;
        private float AttackReach => StartBand.y > 0f ? StartBand.y : _data.attackRange;

        public EnemyState State => _state;
        public bool IsDormant => _state == EnemyState.Dormant || (_state == EnemyState.Stunned && _wakePendingAfterStun);
        public bool IsWaking => _state == EnemyState.Waking;
        public float WakeElapsed => _wakeElapsed;
        private float WakeDuration => _data.wakeDurationOverride > 0f ? _data.wakeDurationOverride : WakeSeconds;
        public bool IsWindingUp => _windingUp;

        /// <summary>
        /// Seconds until the combat authority would accept this monster's next attack (weapon cooldown, a parry or block reaction,
        /// a guard stagger, a swing still running). The agent sets it before every tick. A windup starts only when the lock is over
        /// by the time the windup ends, so a telegraph is never followed by a refused strike.
        /// </summary>
        public float AttackLockRemaining { get; set; }

        /// <summary>The authority refused the strike this windup ended in: try again shortly instead of waiting a full cooldown.</summary>
        public void NotifyAttackRefused()
        {
            _attackCooldownLeft = Mathf.Min(_attackCooldownLeft, RefusedRetrySeconds);
        }

        /// <summary>Seconds before a monster whose strike was refused may wind up again.</summary>
        public const float RefusedRetrySeconds = 0.25f;

        private bool AttackLocked(float windup) => AttackLockRemaining > Mathf.Max(0.05f, windup);
        public bool IsStunned => _state == EnemyState.Stunned;
        public float WindupProgress => _windingUp ? 1f - Mathf.Clamp01(_windupLeft / Mathf.Max(0.05f, _data.attackWindup)) : 0f;
        public float WindupRemaining => Mathf.Max(0f, _windupLeft);
        public Vector3 LastKnownPosition => _lastKnownPosition;
        public Vector3 PatrolTarget => _patrolTarget;

        /// <summary>
        /// The direction committed when the windup started, flattened to the ground plane. The swept swing (D1c4) is
        /// aimed along this same vector, so the telegraph the player sees is the hit that arrives -
        /// stepping out of the warned wedge is a real dodge, not a coincidence.
        /// Zero until a windup has happened at least once.
        /// </summary>
        public Vector3 TelegraphDirection => _telegraphDirection;

        private void BuildPatrolPoints()
        {
            _patrolPoints.Clear();
            float radius = Mathf.Max(1f, _data.patrolRadius);

            for (int i = 0; i < 4; i++)
            {
                float angle = (i / 4f) * Mathf.PI * 2f + Random.value * 0.6f;
                Vector3 candidate = _home + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (_nav == null || _nav.IsWalkableWorld(candidate)) _patrolPoints.Add(candidate);
            }

            if (_patrolPoints.Count == 0) _patrolPoints.Add(_home);
            _patrolTarget = _patrolPoints[0];
        }

        /// <summary>
        /// A Bell Keeper in this module rang: wake if asleep and head for the player it rang about, remembering the spot as freshly heard so
        /// the chase does not lapse straight back into a patrol. The player is acquired normally once it is within perception.
        /// </summary>
        public void NotifyAlarm(Vector3 at, float now)
        {
            if (_state == EnemyState.Dead || _data.IsAlarmRinger) return;
            _lastKnownPosition = at;
            _lastHeardAt = now;
            _lastSeenAt = Mathf.Max(_lastSeenAt, now - _data.memoryDuration * 0.5f);
            if (_state == EnemyState.Dormant) BeginWake();
            else if (_state == EnemyState.Patrol || _state == EnemyState.Investigate) _state = EnemyState.Chase;
        }

        public void NotifyDamaged(DamageInfo damage)
        {
            _lastKnownPosition = damage.SourcePosition;
            _lastSeenAt = Time.time;

            if (_state == EnemyState.Dormant) BeginWake();
            else if (_state == EnemyState.Patrol || _state == EnemyState.Investigate) _state = EnemyState.Chase;
        }

        public BrainOrder Tick(float dt, float now, Vector3 self, Vector3 facing, ICombatEntity target)
        {
            if (_state == EnemyState.Dead) return BrainOrder.Hold(self);

            if (_state == EnemyState.Waking)
            {
                float duration = WakeDuration;
                _wakeElapsed = Mathf.Min(duration, _wakeElapsed + Mathf.Max(0f, dt));
                if (_wakeElapsed >= duration) _state = EnemyState.Chase;
                // Even the completion tick cannot move or deal an immediate attack.
                return BrainOrder.Hold(self);
            }

            _attackCooldownLeft = Mathf.Max(0f, _attackCooldownLeft - dt);

            if (_state == EnemyState.Stunned) return BrainOrder.Hold(self);

            bool targetAlive = target != null && !target.IsDead;
            Vector3 targetCenter = targetAlive ? target.CombatCenter : _lastKnownPosition;

            bool visible = targetAlive && CanSee(self, facing, targetCenter);
            bool heard = targetAlive && DistanceXZ(self, targetCenter) <= _data.hearingRange;
            if (!heard && target != null && _lastHeardTargetId == target.CombatId) _lastHeardTargetId = 0;
            bool newSound = heard && _lastHeardTargetId != target.CombatId;
            if (newSound)
            {
                _lastHeardTargetId = target.CombatId;
                _lastHeardAt = now;
            }
            bool heardWithinMemory = heard && now - _lastHeardAt <= _data.memoryDuration;

            if (visible)
            {
                _lastKnownPosition = targetCenter;
                _lastSeenAt = now;
            }
            else if (newSound)
            {
                // Hearing supplies one last-known search point even when a closed door blocks sight. Do not
                // refresh it every frame: that would reveal and track an occluded player's exact position indefinitely.
                _lastKnownPosition = targetCenter;
            }

            if (_state == EnemyState.Dormant)
            {
                if (targetAlive && (visible || heardWithinMemory)) BeginWake();
                return BrainOrder.Hold(self);
            }

            if (targetAlive && (visible || heardWithinMemory) && _state != EnemyState.Chase && _state != EnemyState.Attack)
            {
                _state = EnemyState.Chase;
            }

            float distanceToTarget = DistanceXZ(self, _lastKnownPosition);

            switch (_state)
            {
                case EnemyState.Patrol:
                    return TickPatrol(self, dt);

                case EnemyState.Investigate:
                    if (now > _investigateUntil)
                    {
                        _state = EnemyState.Patrol;
                        _patrolTarget = PickPatrolPoint();
                    }
                    return TickMoveTo(self, _lastKnownPosition, _data.patrolSpeed);

                case EnemyState.Chase:
                    if (_data.IsAlarmRinger) return TickRinger(self, targetAlive ? target : null, targetCenter, visible, dt, now);
                    return TickChase(self, facing, targetAlive ? target : null, targetCenter, visible, dt, now);

                case EnemyState.Attack:
                    return TickAttack(self, facing, targetAlive ? target : null, targetCenter, visible, dt);
            }

            return BrainOrder.Hold(self);
        }

        private void BeginWake()
        {
            _state = EnemyState.Waking;
            _wakeElapsed = 0f;
            _windingUp = false;
            _windupLeft = 0f;
        }

        private BrainOrder TickPatrol(Vector3 self, float dt)
        {
            if (DistanceXZ(self, _patrolTarget) < 1.1f) _patrolTarget = PickPatrolPoint();
            return TickMoveTo(self, _patrolTarget, _data.patrolSpeed);
        }

        private BrainOrder TickChase(Vector3 self, Vector3 facing, ICombatEntity target, Vector3 targetCenter, bool visible, float dt, float now)
        {
            if (target == null)
            {
                _state = EnemyState.Investigate;
                _investigateUntil = now + Mathf.Max(0.5f, _data.investigateTime);
                return TickMoveTo(self, _lastKnownPosition, _data.patrolSpeed);
            }

            if (_data.IsArcher) return TickRangedChase(self, target, targetCenter, visible, now);

            float distance = DistanceXZ(self, targetCenter);

            if (distance <= AttackReach && visible && WithinMeleeHeight(self, targetCenter))
            {
                _state = EnemyState.Attack;
                _windingUp = false;
                _attackConsumed = false;
                _windupLeft = 0f;
            }

            if (!visible && now - Mathf.Max(_lastSeenAt, _lastHeardAt) > _data.memoryDuration)
            {
                _state = EnemyState.Investigate;
                _investigateUntil = now + Mathf.Max(0.5f, _data.investigateTime);
                return TickMoveTo(self, _lastKnownPosition, _data.patrolSpeed);
            }

            Vector3 destination = visible ? targetCenter : _lastKnownPosition;
            float stopDistance = Mathf.Max(_data.attackRange * 0.75f, StartBand.x);

            if (distance <= stopDistance && WithinMeleeHeight(self, targetCenter))
            {
                return new BrainOrder(self, 0f, false, targetCenter);
            }

            BrainOrder move = TickMoveTo(self, destination, _data.chaseSpeed);
            return new BrainOrder(move.MoveTo, move.Speed, false, targetCenter);
        }

        private BrainOrder TickAttack(Vector3 self, Vector3 facing, ICombatEntity target, Vector3 targetCenter, bool visible, float dt)
        {
            if (target == null)
            {
                // The target died or left: the windup ends with nothing delivered (it must not stay lit, or an archer stay drawn).
                _state = EnemyState.Chase;
                _windingUp = false;
                return BrainOrder.Hold(self);
            }

            if (_data.IsArcher) return TickRangedAttack(self, targetCenter, visible, dt);

            float distance = DistanceXZ(self, targetCenter);

            if (!visible || distance > AttackReach * 1.35f || !WithinMeleeHeight(self, targetCenter))
            {
                _state = EnemyState.Chase;
                _windingUp = false;
                return BrainOrder.Hold(self);
            }

            BrainOrder faceOnly = new BrainOrder(self, 0f, false, targetCenter);

            if (_attackCooldownLeft > 0f)
            {
                if (_windingUp)
                {
                    _windupLeft -= dt;
                    if (_windupLeft <= 0f) _windingUp = false;
                }

                if (!_windingUp && distance < _data.meleeRetreatDistance && _data.meleeRetreatSpeed > 0f &&
                    TryRetreatPoint(self, self - targetCenter, 0.9f, out Vector3 retreat))
                    return new BrainOrder(retreat, _data.meleeRetreatSpeed, false, targetCenter);
                // Waiting out the cooldown just beyond reach: step back in so the next swing can land.
                if (!_windingUp && distance > AttackReach)
                {
                    BrainOrder close = TickMoveTo(self, targetCenter, _data.chaseSpeed);
                    return new BrainOrder(close.MoveTo, close.Speed, false, targetCenter);
                }
                return faceOnly;
            }

            if (!_windingUp)
            {
                // Out of reach (the hold band is wider than the start reach): close in rather than swing at the air.
                if (distance > AttackReach)
                {
                    _state = EnemyState.Chase;
                    BrainOrder close = TickMoveTo(self, targetCenter, _data.chaseSpeed);
                    return new BrainOrder(close.MoveTo, close.Speed, false, targetCenter);
                }
                if (AttackLocked(_data.attackWindup)) return faceOnly;

                _windingUp = true;
                _windupLeft = Mathf.Max(0.05f, _data.attackWindup);
                _attackConsumed = false;

                // Commit the warned direction now, while the player can still read it and react.
                _telegraphDirection = FlattenDirection(targetCenter - self);
                return faceOnly;
            }

            _windupLeft -= dt;

            if (_windupLeft <= 0f)
            {
                _windingUp = false;
                _attackCooldownLeft = Mathf.Max(0.2f, _data.attackCooldown);

                if (_attackConsumed) return faceOnly;
                _attackConsumed = true;

                return new BrainOrder(self, 0f, true, targetCenter);
            }

            return faceOnly;
        }

        // ------------------------------------------------------------------ ranged (archer) tactics
        // A bowman has no melee: it holds a distance band, needs a clear line to the target, draws (the windup is the visible
        // telegraph: bow raised, string pulled) and releases when the draw ends. Close in, it backs off or strafes; cornered, it
        // shoots anyway. Melee monsters never reach this code.

        private float _strafeSign = 1f;
        private float _strafeFlipAt;

        /// <summary>True when the last retreat search found nowhere to go while the target was inside the flee distance.</summary>
        public bool IsCornered { get; private set; }

        public const float ArcherRetreatStep = 3f;

        /// <summary>Seconds an archer keeps backing away from a target inside its flee distance before it draws at point blank anyway (a
        /// faster player who follows it would otherwise keep it from ever shooting).</summary>
        public const float ArcherFleeBudget = 2.5f;
        private float _fleeSince = -1f;

        private static readonly float[] RetreatAngles = { 0f, 35f, -35f, 70f, -70f, 110f, -110f };

        private bool TryRetreatPoint(Vector3 self, Vector3 away, float step, out Vector3 point)
        {
            away.y = 0f;
            if (away.sqrMagnitude < 0.0001f) away = Vector3.back;
            away.Normalize();
            for (int i = 0; i < RetreatAngles.Length; i++)
            {
                Vector3 direction = Quaternion.Euler(0f, RetreatAngles[i], 0f) * away;
                Vector3 candidate = self + direction * step;
                if (_nav != null && !_nav.IsWalkableWorld(candidate)) continue;
                if (Physics.Raycast(self + Vector3.up * 0.6f, direction, step + 0.4f, _levelMask, QueryTriggerInteraction.Ignore)) continue;
                point = candidate;
                return true;
            }
            point = self;
            return false;
        }

        private bool TryStrafePoint(Vector3 self, Vector3 targetCenter, float now, out Vector3 point)
        {
            if (now >= _strafeFlipAt) { _strafeSign = -_strafeSign; _strafeFlipAt = now + 2.4f; }
            Vector3 radial = self - targetCenter; radial.y = 0f;
            if (radial.sqrMagnitude < 0.0001f) { point = self; return false; }
            Vector3 side = Vector3.Cross(Vector3.up, radial.normalized) * _strafeSign;
            for (int k = 0; k < 2; k++)
            {
                Vector3 candidate = self + side * 2.2f;
                if ((_nav == null || _nav.IsWalkableWorld(candidate)) &&
                    !Physics.Raycast(self + Vector3.up * 0.6f, side, 2.6f, _levelMask, QueryTriggerInteraction.Ignore)) { point = candidate; return true; }
                side = -side; _strafeSign = -_strafeSign;
            }
            point = self;
            return false;
        }

        private BrainOrder TickRangedChase(Vector3 self, ICombatEntity target, Vector3 targetCenter, bool visible, float now)
        {
            if (!visible && now - Mathf.Max(_lastSeenAt, _lastHeardAt) > _data.memoryDuration)
            {
                _state = EnemyState.Investigate;
                _investigateUntil = now + Mathf.Max(0.5f, _data.investigateTime);
                return TickMoveTo(self, _lastKnownPosition, _data.patrolSpeed);
            }

            float distance = DistanceXZ(self, targetCenter);
            float maxRange = Mathf.Max(_data.rangedMinDistance + 1f, _data.rangedMaxDistance);

            if (visible && distance <= maxRange)
            {
                // A player inside the flee distance makes the archer break away until it is back at its preferred minimum distance
                // (owner request, 30 Nov: break the distance, then shoot again). The flee budget still ends it, so a faster pursuer
                // gets a point-blank arrow instead of an archer that never shoots.
                bool canFlee = TryRetreatPoint(self, self - targetCenter, ArcherRetreatStep, out Vector3 fleePoint);
                bool inside = distance < _data.rangedFleeDistance;
                if (_fleeSince < 0f) { if (inside && canFlee) _fleeSince = now; }
                else if (distance >= _data.rangedMinDistance || !canFlee) _fleeSince = -1f;   // distance restored, or nowhere to go
                bool fledTooLong = _fleeSince >= 0f && now - _fleeSince > ArcherFleeBudget;
                bool disengaging = _fleeSince >= 0f && !fledTooLong;
                IsCornered = inside && (!canFlee || fledTooLong);
                if (fledTooLong && !inside) _fleeSince = -1f;
                if (_attackCooldownLeft <= 0f && (!disengaging || IsCornered))
                {
                    // Ready and clear: the draw starts on the next tick.
                    _state = EnemyState.Attack;
                    _windingUp = false;
                    _attackConsumed = false;
                    _windupLeft = 0f;
                    return new BrainOrder(self, 0f, false, targetCenter);
                }

                // It turns and runs (it does not back away facing the player), then turns back to draw.
                if ((disengaging || distance < _data.rangedMinDistance) && canFlee)
                    return new BrainOrder(fleePoint, _data.chaseSpeed, false, fleePoint);
                if (_attackCooldownLeft > 0f && TryStrafePoint(self, targetCenter, now, out Vector3 strafe))
                    return new BrainOrder(strafe, _data.patrolSpeed * 1.4f, false, targetCenter);
                return new BrainOrder(self, 0f, false, targetCenter);
            }

            IsCornered = false;
            Vector3 destination = visible ? targetCenter : _lastKnownPosition;
            BrainOrder move = TickMoveTo(self, destination, _data.chaseSpeed);
            return new BrainOrder(move.MoveTo, move.Speed, false, targetCenter);
        }

        private BrainOrder TickRangedAttack(Vector3 self, Vector3 targetCenter, bool visible, float dt)
        {
            float distance = DistanceXZ(self, targetCenter);
            float maxRange = Mathf.Max(_data.rangedMinDistance + 1f, _data.rangedMaxDistance);
            BrainOrder faceOnly = new BrainOrder(self, 0f, false, targetCenter);

            // Losing the line (or the range) breaks the draw; nothing is released.
            if (!visible || distance > maxRange * 1.25f)
            {
                _state = EnemyState.Chase;
                _windingUp = false;
                return faceOnly;
            }

            if (!_windingUp)
            {
                if (_attackCooldownLeft > 0f) { _state = EnemyState.Chase; return faceOnly; }
                if (AttackLocked(_data.attackWindup)) return faceOnly;
                _windingUp = true;
                _windupLeft = Mathf.Max(0.05f, _data.attackWindup);
                _attackConsumed = false;
                _telegraphDirection = FlattenDirection(targetCenter - self);
                return faceOnly;
            }

            _windupLeft -= dt;
            _telegraphDirection = FlattenDirection(targetCenter - self);
            if (_windupLeft > 0f) return faceOnly;

            _windingUp = false;
            _attackCooldownLeft = Mathf.Max(0.2f, _data.attackCooldown);
            _state = EnemyState.Chase;
            if (_attackConsumed) return faceOnly;
            _attackConsumed = true;
            return new BrainOrder(self, 0f, true, targetCenter);
        }

        // ------------------------------------------------------------------ alarm ringer (Bell Keeper)
        // Our design (no reference counterpart): it never attacks. While it remembers a player it rings, flees until the player is
        // alarmSafeDistance away, and every alarmInterval asks the agent to rouse the monsters of its module.

        private float _alarmCooldownLeft;
        private bool _alarmCallDue;

        /// <summary>True while a ringer is raising the alarm (it remembers a player).</summary>
        public bool IsRinging => _data.IsAlarmRinger && _state == EnemyState.Chase;

        /// <summary>One alarm call is due; the agent consumes it and rouses its module.</summary>
        public bool ConsumeAlarmCall()
        {
            bool due = _alarmCallDue;
            _alarmCallDue = false;
            return due;
        }

        private BrainOrder TickRinger(Vector3 self, ICombatEntity target, Vector3 targetCenter, bool visible, float dt, float now)
        {
            if (target == null || (!visible && now - Mathf.Max(_lastSeenAt, _lastHeardAt) > _data.memoryDuration))
            {
                _state = EnemyState.Investigate;
                _investigateUntil = now + Mathf.Max(0.5f, _data.investigateTime);
                _alarmCooldownLeft = 0f;
                return BrainOrder.Hold(self);
            }

            _alarmCooldownLeft -= dt;
            if (_alarmCooldownLeft <= 0f)
            {
                _alarmCallDue = true;
                _alarmCooldownLeft = Mathf.Max(0.25f, _data.alarmInterval);
            }

            Vector3 threat = visible ? targetCenter : _lastKnownPosition;
            if (DistanceXZ(self, threat) < _data.alarmSafeDistance
                && TryRetreatPoint(self, self - threat, ArcherRetreatStep, out Vector3 flee))
                return new BrainOrder(flee, _data.chaseSpeed, false, flee);
            return new BrainOrder(self, 0f, false, threat);
        }

        private BrainOrder TickMoveTo(Vector3 self, Vector3 destination, float speed)
        {
            if (_nav == null) return new BrainOrder(destination, speed, false, destination);
            return new BrainOrder(destination, speed, false, destination);
        }

        private Vector3 PickPatrolPoint()
        {
            if (_patrolPoints.Count == 0) return _home;
            _patrolIndex = (_patrolIndex + 1) % _patrolPoints.Count;
            return _patrolPoints[_patrolIndex];
        }

        /// <summary>
        /// D1c4: puts the brain into (or takes it out of) the Stunned state. A stunned brain holds still, winds nothing up and
        /// requests no attack; EnemyAgent reports no active weapon while stunned, so the authority ends a swing the stun
        /// interrupted. Nothing in the game stuns an enemy yet (the state existed but was never entered); this is the seam a
        /// stun source will use, and the gates pin the swing cancel through it. Leaving the stun resumes with a chase.
        /// </summary>
        public void SetStunned(bool stunned)
        {
            if (_state == EnemyState.Dead) return;

            if (stunned)
            {
                _wakePendingAfterStun |= IsDormant || IsWaking;
                _state = EnemyState.Stunned;
                _windingUp = false;
                _windupLeft = 0f;
            }
            else if (_state == EnemyState.Stunned)
            {
                if (_wakePendingAfterStun) { _wakePendingAfterStun = false; BeginWake(); }
                else _state = EnemyState.Chase;
            }
        }

        public void MarkDead()
        {
            _state = EnemyState.Dead;
            _windingUp = false;
        }

        private bool CanSee(Vector3 self, Vector3 facing, Vector3 targetCenter)
        {
            Vector3 eye = self + Vector3.up * 1.35f;
            Vector3 toTarget = targetCenter - eye;
            float distance = toTarget.magnitude;

            if (distance > Mathf.Max(1f, _data.sightRange)) return false;

            Vector3 flatFacing = new Vector3(facing.x, 0f, facing.z);
            Vector3 flatTo = new Vector3(toTarget.x, 0f, toTarget.z);

            if (flatTo.sqrMagnitude > 0.04f && flatFacing.sqrMagnitude > 0.0001f)
            {
                float angle = Vector3.Angle(flatFacing, flatTo);
                if (angle > Mathf.Max(20f, _data.sightCone * 0.5f) && distance > 3.5f) return false;
            }

            return HitScanner.HasLineOfSight(eye, targetCenter, _levelMask, 0.3f);
        }

        // Compare chest heights, not the target chest against our feet. Normal ground/crouch
        // combat keeps its existing horizontal ranges; a terrace target must be pursued upstairs.
        private static bool WithinMeleeHeight(Vector3 self, Vector3 targetCenter) =>
            Mathf.Abs(targetCenter.y - (self.y + 1.15f)) <= 1.1f;

        private static float DistanceXZ(Vector3 a, Vector3 b)
        {
            Vector3 delta = a - b;
            delta.y = 0f;
            return delta.magnitude;
        }

        private static Vector3 FlattenDirection(Vector3 direction)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            return flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized;
        }
    }
}
