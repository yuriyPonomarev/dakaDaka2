using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Emberdelve.App")]
[assembly: InternalsVisibleTo("Emberdelve.Runtime")]
#if UNITY_EDITOR
[assembly: InternalsVisibleTo("Emberdelve.Combat.Tests.EditMode")]
[assembly: InternalsVisibleTo("Emberdelve.Editor")]
#endif
