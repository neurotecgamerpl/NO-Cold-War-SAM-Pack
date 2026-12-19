using System;
using S75Pack;

class SmokeRenderRecoveryTests {
    static void Check(bool success, string failure) {
        if (!success) throw new Exception(failure);
    }
    static void Main() {
        var recovery = new SmokeRenderRecovery();
        Check(!recovery.UsedInFrame(0) && !recovery.MissedFrame(1), "Empty scene activated smoke");
        for (int frame=2; frame<=120; frame++) {
            recovery.Begin(frame);
            recovery.Begin(frame);
            recovery.Complete(frame);
            Check(recovery.UsedInFrame(frame) && !recovery.MissedFrame(frame), "Second camera lost");
            recovery.Complete(frame);
            Check(!recovery.MissedFrame(frame+1), "Finished camera triggered fallback");
        }
        recovery.Begin(121);
        recovery.Begin(121);
        recovery.Complete(121);
        recovery.Complete(120);
        Check(recovery.MissedFrame(122), "Skipped execution was not detected");
        Check(recovery.Disable(), "First failure was not reported");
        for (int frame=122; frame<300; frame++) {
            Check(recovery.Disabled && !recovery.UsedInFrame(frame) && !recovery.MissedFrame(frame), "Fallback did not persist");
            Check(!recovery.Disable(), "Diagnostic repeated");
        }
        Console.WriteLine("Recovery passed for two cameras, a skipped pass and subsequent frames.");
    }
}
