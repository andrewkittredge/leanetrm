namespace OpenEtrm.Api;

// The runtime set (docs/ai-assistant.md §7.5): limits that ship with the application, never host configuration.
// Every turn records the version its process applied.
static class RuntimeSet
{
    public const int TestOutputTokens = 256;
    // Below the ordinary request deadline it runs under (15 seconds in the example limits; hosts may select up to 29),
    // leaving time to close the test and answer.
    public static readonly TimeSpan TestDeadline = TimeSpan.FromSeconds(10);
    // An agent version's instructions, in characters, so a save's body stays under 32 KB at four bytes each (§7.5).
    public const int AgentInstructions = 6000;
    // The longest grant a version may ask for (§7.1).
    // turns_v7 bounds a tool read by its agent version's time per read and its turn's deadline (D245); turns_v9 adds Save curve
    // draft, whose step is recorded in its write's transaction (D260); turns_v10 has Read current page carry the Blotter's
    // layout its page report states (D271). turns_v8 is reserved for the installation limits (P42).
    // turns_v11 adds authorized workspace operations and ask-time page guidance (D284).
    // turns_v14 adds bounded workspace-page target handles for native entry navigation (D319).
    // turns_v15 restores identity-only report admission for every named browser page (D325).
    // turns_v16 adds native physical operations and explicit facility business-date pins (D327).
    // turns_v17 adds explicit digest modes and typed unsaved swap fields (D335).
    // turns_v18 adds reviewed daily gas commercial cash determinations (D338).
    // turns_v19 adds explicit manual gas services, acknowledgments and paired transfers (D339).
    // turns_v21 adds the lifecycle workspace over product-native actions and exact-request approval (D401).
    // turns_v22 acquires financial context only on an explicit tool request and uses installation-owned guidance.
    // turns_v23 adds per-question opt-in personal chat-history search.
    public const string Turns = "turns_v23";
    // A question, in characters, so an ask's body stays under 32 KB at four bytes each beside its page report of 8 KiB.
    public const int QuestionLength = 4000;
    // The turns a workspace runs at once.
    // Above every ordinary request deadline a host may select (ProcessLimits), so admission never takes an ask still pinning
    // its context for a stuck one.
    public const int AdmissionSeconds = 30;
    // How long streamed text gathers before one publication, and the most UTF-8 bytes one publication carries.
    public static readonly TimeSpan TextCoalescing = TimeSpan.FromMilliseconds(250);
    public const int TextChunkBytes = 2048;
    // The most records and UTF-8 bytes one tool result returns; a larger result is refused whole, never truncated (§7.3).
    // The connections each scope's agent reads may hold on each login, above its workspace turns, which read one at a time
    // (§7.4), and the most time per read a version may set (0120), which the database also enforces (D245).
    public const int MaxReadSeconds = 30;
    // The wait before a turn's first retry, doubled for each later one.
    public static readonly TimeSpan RetryBackoff = TimeSpan.FromSeconds(1);
    // The longest one worker write may take, and the wait before a write that must land is tried again.
    public static readonly TimeSpan WorkerWrite = TimeSpan.FromSeconds(5), WorkerRetry = TimeSpan.FromSeconds(2);
    // The live event stream (§8): the longest an open stream stays silent before a comment, below the hosted gateway's
    // read timeout of 20 seconds (§11); the most of its turn's events one read sends, its replay window, above a cut
    // subscriber's buffer and the events a reconnect's wait adds; and the signals one subscriber buffers before it is cut.
    public static readonly TimeSpan StreamHeartbeat = TimeSpan.FromSeconds(15);
    public const int ReplayEvents = 256, SubscriberEvents = 64;
}
