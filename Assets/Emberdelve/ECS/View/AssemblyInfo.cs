using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Emberdelve.Runtime")]
#if UNITY_EDITOR
[assembly: InternalsVisibleTo("Emberdelve.Editor")]
[assembly: InternalsVisibleTo("Emberdelve.Visual.Tests.EditMode")]
[assembly: InternalsVisibleTo("Emberdelve.Combat.Tests.EditMode")]
#endif
