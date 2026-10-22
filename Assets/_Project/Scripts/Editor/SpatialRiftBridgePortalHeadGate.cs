#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

public static partial class SpatialRiftBridgeCommands
{
    /// <summary>Pure synthetic pose tests. Does not touch a scene, XR rig or progression.</summary>
    public static string PortalHeadGateQA(string label)
    {
        var report = new StringBuilder();
        report.AppendLine("PORTAL HEAD CROSSING GATE — SYNTHETIC EDITOR LOGIC TESTS");
        report.AppendLine("No scene objects, transforms, input, progression or headset claims. Hand rejection also requires the production caller to supply the HMD camera exclusively.");
        int pass = 0, fail = 0;
        void Check(string name, Func<bool> test)
        {
            try
            {
                bool ok = test();
                if (ok) pass++; else fail++;
                report.AppendLine((ok ? "PASS " : "FAIL ") + name);
            }
            catch (Exception error) { fail++; report.AppendLine("FAIL " + name + ": " + error); }
        }

        Check("slow natural walk crosses exactly once", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm();
            for (int i = 0; i <= 160; i++) run.At(.30f - i * .003f);
            return run.Events == 1 && !run.Gate.Armed;
        });
        Check("fast continuous walk below jump threshold", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.24f); run.At(-.10f);
            return run.Events == 1;
        });
        Check("front dwell is continuous and at least .15 seconds", () =>
        {
            var run = new PortalHeadGateTestRun(); run.At(.30f); run.At(.30f, dt: .07f);
            bool first = !run.Gate.Armed; run.At(.30f, dt: .07f);
            bool early = !run.Gate.Armed; run.At(.19f); run.At(.30f); run.At(.30f, dt: .10f);
            bool restarted = !run.Gate.Armed; run.At(.30f, dt: .05f);
            return first && early && restarted && run.Gate.Armed;
        });
        Check("closed portal cannot arm; opening behind cannot trigger", () =>
        {
            var run = new PortalHeadGateTestRun();
            for (int i = 0; i < 20; i++) run.At(.30f, open: false);
            run.At(.10f, open: false); run.At(-.10f, open: false);
            for (int i = 0; i < 20; i++) run.At(-.10f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("closed-portal dwell is not inherited when portal opens", () =>
        {
            var run = new PortalHeadGateTestRun();
            for (int i = 0; i < 20; i++) run.At(.30f, open: false);
            run.At(.30f); run.At(.10f); run.At(-.10f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("starting behind and rear-to-front passage cannot trigger", () =>
        {
            var run = new PortalHeadGateTestRun();
            for (int i = 0; i <= 20; i++) run.At(-.20f + i * .025f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("outside either side of frame rejected", () => Outside(.77f, 1.69f) && Outside(-.77f, 1.69f));
        Check("above and below safe frame rejected", () => Outside(0, 2.88f) && Outside(0, .50f));
        Check("exact left and right edge excluded", () => Outside(.76f, 1.69f) && Outside(-.76f, 1.69f));
        Check("interior near frame edge remains traversable", () => !Outside(.74f, 1.69f) && !Outside(0, 2.85f));
        Check("crossing outside then sliding behind into centre rejected", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(.90f);
            run.At(.10f, .90f); run.At(-.01f, .90f); run.At(-.06f, .60f); run.At(-.10f, .30f); run.At(-.10f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("diagonal segment hits outside even if rear endpoint is inside", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(.90f);
            run.At(.015f, .90f); run.At(-.10f, .70f);
            return run.Events == 0;
        });
        Check("lateral skim exits aperture before rear confirmation", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(.74f); run.At(.10f, .74f);
            run.At(-.01f, .74f); run.At(-.04f, .80f);
            return run.Events == 0;
        });
        Check("tiny rear excursion does not trigger until confirmation", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.05f); run.At(-.01f);
            run.At(-.025f); run.At(-.005f);
            bool waiting = run.Events == 0 && run.Gate.Armed;
            run.At(-.04f); return waiting && run.Events == 1;
        });
        Check("retreat to front cancels pending; fresh interior crossing still works", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.05f); run.At(-.01f);
            run.At(.04f); bool waiting = run.Events == 0 && run.Gate.Armed;
            run.At(-.04f); return waiting && run.Events == 1;
        });
        Check("outside crossing after shallow retreat does not reuse pending crossing", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(.74f); run.At(.05f, .74f); run.At(-.01f, .74f);
            run.At(.01f, .80f); run.At(-.04f, .80f);
            return run.Events == 0;
        });
        Check("hands cannot invoke a collider callback on pure HMD gate", () =>
        {
            var type = typeof(PortalHeadCrossingGate);
            return !typeof(MonoBehaviour).IsAssignableFrom(type)
                && type.GetMethod("OnTriggerEnter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null
                && type.GetMethod("OnCollisionEnter", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null;
        });
        Check("XR Origin movement invalidates armed crossing", () => Invalidated(r => r.At(.05f, origin: new Vector3(.002f, 0, 0))));
        Check("XR Origin yaw recenter invalidates armed crossing", () => Invalidated(r => r.At(.05f, rotation: Quaternion.Euler(0, .20f, 0))));
        Check("XR Origin pitch recenter also invalidates armed crossing", () => Invalidated(r => r.At(.05f, rotation: Quaternion.Euler(.20f, 0, 0))));
        Check("small root increments are measured against stable baseline", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm();
            run.At(.10f, origin: new Vector3(.0007f, 0, 0));
            bool held = run.Gate.Armed;
            run.At(-.05f, origin: new Vector3(.0014f, 0, 0));
            return held && run.Events == 0 && !run.Gate.Armed;
        });
        Check("head teleport across portal rejected", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(-.20f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("continuous joystick passage arms while moving and fires once", () =>
        {
            var gate = new PortalHeadCrossingGate(); int events = 0;
            for(int i=0;i<70;i++)
            {
                float distance=i*.02f;
                if(gate.Sample(new Vector3(0,1.69f,1-distance+PortalHeadCrossingGate.PlaneZ),
                    Vector3.back*distance,Quaternion.identity,true,true,.02f,true))events++;
            }
            return events==1;
        });
        Check("slow joystick drift is accepted only when explicitly authorized", () =>
        {
            var gate = new PortalHeadCrossingGate(); int events=0;
            for(int i=0;i<600;i++)
            {
                float distance=i*.001f;
                if(gate.Sample(new Vector3(0,1.69f,.4f-distance+PortalHeadCrossingGate.PlaneZ),
                    Vector3.back*distance,Quaternion.identity,true,true,.02f,true))events++;
            }
            return events==1;
        });
        Check("teleport rejected even with held movement input", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm();
            return !run.Gate.Sample(new Vector3(0,1.69f,.05f),Vector3.back*.8f,
                Quaternion.identity,true,true,.02f,true) && !run.Gate.Armed;
        });
        Check("snap turn rejected even with held movement input", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm();
            return !run.Gate.Sample(new Vector3(0,1.69f,.05f),Vector3.back*.02f,
                Quaternion.Euler(0,45,0),true,true,.02f,true) && !run.Gate.Armed;
        });
        foreach(float step in new[]{.28f,-.28f})
            Check("joystick crosses a configured vertical sill step "+step,()=>
            {
                var gate=new PortalHeadCrossingGate();int events=0;
                for(int i=0;i<70;i++)
                {
                    float d=i*.02f,y=i>=45?step:0;
                    if(gate.Sample(new Vector3(0,1.69f+y,1-d+PortalHeadCrossingGate.PlaneZ),
                        new Vector3(0,y,-d),Quaternion.identity,true,true,.02f,true,.32f))events++;
                }
                return events==1;
            });
        Check("step allowance cannot authorize horizontal teleport",()=>
        {
            var run=new PortalHeadGateTestRun();run.Arm();
            return !run.Gate.Sample(new Vector3(0,1.69f,.05f),new Vector3(0,.28f,-.28f),
                Quaternion.identity,true,true,.02f,true,.32f) && !run.Gate.Armed;
        });
        Check("step allowance cannot authorize an unrequested origin jump",()=>
        {
            var run=new PortalHeadGateTestRun();run.Arm();
            return !run.Gate.Sample(new Vector3(0,1.97f,.05f),new Vector3(0,.28f,0),
                Quaternion.identity,true,true,.02f,false,.32f) && !run.Gate.Armed;
        });
        Check("step allowance cannot authorize an excessive vertical jump",()=>
        {
            var run=new PortalHeadGateTestRun();run.Arm();
            return !run.Gate.Sample(new Vector3(0,1.97f,.05f),new Vector3(0,.4f,-.02f),
                Quaternion.identity,true,true,.02f,true,.32f) && !run.Gate.Armed;
        });
        Check("long sample gap invalidates crossing", () => Invalidated(r => r.At(.05f, dt: .21f)));
        Check("pause dt=0 invalidates crossing", () => Invalidated(r => r.At(.05f, dt: 0)));
        Check("negative dt invalidates crossing", () => Invalidated(r => r.At(.05f, dt: -.01f)));
        Check("tracking loss invalidates crossing", () => Invalidated(r => r.At(.05f, tracked: false)));
        Check("closed portal after arming invalidates crossing", () => Invalidated(r => r.At(.05f, open: false)));
        Check("NaN and infinite sample time rejected", () => Invalidated(r => r.At(.05f, dt: float.NaN)) && Invalidated(r => r.At(.05f, dt: float.PositiveInfinity)));
        Check("all nonfinite head coordinate components rejected", () => NonfiniteVectors(true));
        Check("all nonfinite origin coordinate components rejected", () => NonfiniteVectors(false));
        Check("all nonfinite quaternion components and zero rotation rejected", () =>
        {
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                for (int axis = 0; axis < 4; axis++)
                {
                    var value = Quaternion.identity; value[axis] = bad;
                    if (!Invalidated(r => r.At(.05f, rotation: value))) return false;
                }
            return Invalidated(r => r.At(.05f, rotation: new Quaternion(0, 0, 0, 0)));
        });
        Check("tracking reacquired behind never accepts stale front baseline", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.05f, tracked: false);
            for (int i = 0; i < 20; i++) run.At(-.10f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("pending shallow crossing is cancelled by tracking loss", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.05f); run.At(-.01f);
            run.At(-.01f, tracked: false); run.At(-.04f); run.At(-.08f);
            return run.Events == 0 && !run.Gate.Armed;
        });
        Check("stationary nonidentity origin and equivalent quaternion sign remain valid", () =>
        {
            var run = new PortalHeadGateTestRun();
            var position = new Vector3(12.5f, .10f, -3.0f);
            var rotation = Quaternion.Euler(0, 52, 0);
            var equivalent = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
            for (int i = 0; i < 10; i++) run.At(.30f, origin: position, rotation: rotation);
            run.At(.10f, origin: position, rotation: equivalent);
            run.At(-.05f, origin: position, rotation: rotation);
            return run.Events == 1;
        });
        Check("after tracking loss a fresh front dwell and passage works", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.05f, tracked: false);
            run.Arm(); run.At(.10f); run.At(-.05f);
            return run.Events == 1;
        });
        Check("repeated rear samples and further passes do not double-fire", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.10f); run.At(-.05f);
            for (int i = 0; i < 20; i++) run.At(-.10f);
            run.At(.10f); run.Arm(); run.At(.10f); run.At(-.05f);
            return run.Events == 1;
        });
        Check("explicit Reset permits a second complete passage", () =>
        {
            var run = new PortalHeadGateTestRun(); run.Arm(); run.At(.10f); run.At(-.05f);
            run.Gate.Reset(); run.Arm(); run.At(.10f); run.At(-.05f);
            return run.Events == 2;
        });

        string summary = "pass=" + pass + " fail=" + fail + " success=" + (fail == 0);
        report.AppendLine(summary);
        string directory = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../AuditBackups/20261016-Portal-Return/QA"));
        Directory.CreateDirectory(directory);
        var safeLabel = new StringBuilder();
        foreach (char value in label ?? "head_gate")
            if (char.IsLetterOrDigit(value) || value == '-' || value == '_') safeLabel.Append(value);
        if (safeLabel.Length == 0) safeLabel.Append("head_gate");
        if (safeLabel.Length > 64) safeLabel.Length = 64;
        string path = System.IO.Path.Combine(directory, "PortalHeadGate_" + safeLabel + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + System.Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
        File.WriteAllText(path, report.ToString(), new UTF8Encoding(false));
        return summary + "\n" + path + "\n" + report;
    }

    static bool Outside(float x, float y)
    {
        var run = new PortalHeadGateTestRun(); run.Arm(x, y); run.At(.10f, x, y); run.At(-.08f, x, y);
        return run.Events == 0;
    }

    static bool Invalidated(Action<PortalHeadGateTestRun> invalidate)
    {
        var run = new PortalHeadGateTestRun(); run.Arm(); invalidate(run);
        bool disarmed = !run.Gate.Armed; run.At(-.05f); run.At(-.10f);
        return disarmed && run.Events == 0;
    }

    static bool NonfiniteVectors(bool head)
    {
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            for (int axis = 0; axis < 3; axis++)
            {
                var value = head ? new Vector3(0, 1.69f, .20f) : Vector3.zero; value[axis] = bad;
                if (!Invalidated(r =>
                {
                    bool fired = head
                        ? r.Gate.Sample(value, Vector3.zero, Quaternion.identity, true, true, .02f)
                        : r.Gate.Sample(new Vector3(0, 1.69f, .20f), value, Quaternion.identity, true, true, .02f);
                    if (fired) r.Events++;
                })) return false;
            }
        return true;
    }
}

sealed class PortalHeadGateTestRun
{
    public readonly PortalHeadCrossingGate Gate = new PortalHeadCrossingGate();
    public int Events;

    // depth is distance from the plane (positive in front), not absolute PortalSystem Z.
    public void At(float depth, float x = 0, float y = 1.69f, float dt = .02f,
        bool tracked = true, bool open = true, Vector3? origin = null, Quaternion? rotation = null)
    {
        if (Gate.Sample(new Vector3(x, y, depth + PortalHeadCrossingGate.PlaneZ),
            origin ?? Vector3.zero, rotation ?? Quaternion.identity, tracked, open, dt)) Events++;
    }

    public void Arm(float x = 0, float y = 1.69f)
    {
        for (int i = 0; i < 10; i++) At(.30f, x, y);
    }
}
#endif
