#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Net.Rules;
using Emberdelve.Player;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    // One sparring partner in a flat offline room. All strikes still use the raid authority.
    [DefaultExecutionOrder(500)]
    public sealed class CisternDuel : MonoBehaviour
    {
        public PlayerRig player, bot;
        public CharacterClassData fighter;
        MeleeCombat blade;
        bool engaged;
        float start;

        void Start()
        {
            if (!NetLobbyBridge.AllowsOfflineTools) { enabled = false; return; }
            var run = GetComponent<RunDirector>();
            if (!run.TryJoin(bot, 1, false, fighter, out var reason))
                throw new System.InvalidOperationException("Cistern bot: " + reason);
            // PlayerAvatar recognizes locally simulated rivals by this component.
            // The room supplies the intent here, with no royale phase or extraction.
            bot.gameObject.AddComponent<Emberdelve.AI.RoyaleBotController>().enabled = false;
            bot.SetInputEnabled(false);
            bot.Movement.ExternalDriven = true;
            blade = bot.GetComponent<MeleeCombat>();
            blade.RemoteDriven = true;
            bot.GetComponent<RangedCombat>().RemoteDriven = true;
            player.Health.Damaged += RestorePlayer;
            bot.Health.Damaged += RestoreBot;
            start = Time.time;
        }

        // Damaged runs before the lethal check. Keep impact feedback, including on overkill.
        void RestorePlayer(DamageInfo hit) => player.Health.SetHealth(player.Health.MaxHealth);
        void RestoreBot(DamageInfo hit) => bot.Health.SetHealth(bot.Health.MaxHealth);

        void OnDestroy()
        {
            if (player && player.Health) player.Health.Damaged -= RestorePlayer;
            if (bot && bot.Health) bot.Health.Damaged -= RestoreBot;
        }

        void Update()
        {
            if (!blade || Time.deltaTime <= 0) return;
            Vector3 delta = player.transform.position - bot.transform.position;
            delta.y = 0;
            float range = delta.magnitude;
            // Keep the entry clear for inspecting the water. Enter the right aisle to duel.
            if (range < 4.5f) engaged = true;
            Vector3 goal = engaged ? player.transform.position :
                new Vector3(3.55f, 0, 1.8f + 1.7f * Mathf.Cos((Time.time - start) * .75f));
            Vector3 step = goal - bot.transform.position;
            step.y = 0;
            float yaw = Mathf.MoveTowardsAngle(bot.transform.eulerAngles.y,
                Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 300 * Time.deltaTime);
            bot.Look.ApplyAimPose(yaw, 0);
            bool strike = engaged && range < 1.42f;
            blade.SetRemoteAttack(strike);
            Vector3 local = Quaternion.Euler(0, -yaw, 0) *
                (strike ? Vector3.zero : Vector3.ClampMagnitude(step * 2, 1));
            var frame = new MoveInputFrame { MoveX = local.x, MoveY = local.z, Yaw = yaw };
            bot.Movement.Step(in frame, Mathf.Min(Time.deltaTime, .1f));
        }
    }
}
#endif
