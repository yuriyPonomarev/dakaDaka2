using UnityEngine;
namespace IronExecutionerMotion
{
    [DisallowMultipleComponent]
    public sealed class IronDashTarget : MonoBehaviour
    {
        [Min(0)] public int health=100;
        public int Hits { get; private set; }
        public void Receive(int amount)
        {
            if(health<=0 || amount<=0)return;
            health=Mathf.Max(0,health-amount);
            Hits++;
        }
    }
}
