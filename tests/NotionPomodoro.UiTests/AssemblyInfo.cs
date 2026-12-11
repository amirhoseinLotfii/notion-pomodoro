using Xunit;

// The FlaUI tests share one app process name (NotionPomodoro.exe) and one
// DPAPI-protected settings store, so parallel classes would kill each other's
// app instances and race on the persisted language. Run them serially.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
