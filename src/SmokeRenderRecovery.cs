namespace S75Pack {
// A graph can be rejected by Unity after recording and before any CWSP callback runs.
internal sealed class SmokeRenderRecovery {
    internal bool Disabled { get; private set; }
    private int frame = -1;
    private int unfinished;

    internal bool UsedInFrame(int currentFrame) {
        return !Disabled && frame >= 0 && currentFrame == frame;
    }
    internal bool MissedFrame(int currentFrame) {
        return !Disabled && unfinished > 0 && currentFrame != frame;
    }
    internal void Begin(int currentFrame) {
        frame = currentFrame;
        unfinished++;
    }
    internal void Complete(int recordedFrame) {
        if (recordedFrame == frame && unfinished > 0) unfinished--;
    }
    internal bool Disable() {
        if (Disabled) return false;
        Disabled = true;
        unfinished = 0;
        return true;
    }
}
}
