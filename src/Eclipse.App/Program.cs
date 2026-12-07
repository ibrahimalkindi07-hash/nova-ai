using Eclipse.Core;

// Minimal bootstrap. This only proves the modules are wired together.
// No orchestration logic is implemented yet — that comes in a later phase.
var core = new EclipseCore();
core.Initialize();

Console.WriteLine($"{core.Name} foundation loaded successfully.");
