using UnityEngine;
using Meta.XR.MRUtilityKit;

public static class PhasePanelPlacement
{
    public enum Side { Right, Left, Unavailable }
    // Anomaly poses are 12 cm off the wall. The panel must be only 4 cm off it.
    public static Pose Beside(Pose anomaly,bool right)
    {
        Vector3 normal=anomaly.rotation*Vector3.forward;
        Vector3 visualRight=Vector3.Cross(Vector3.up,-normal).normalized;
        float offset=.62f+(MRGuidancePanel.WorldSize.x-.32f)*.5f;
        return new Pose(anomaly.position+visualRight*(right?offset:-offset)-normal*.08f,anomaly.rotation*Quaternion.Euler(0,180,0));
    }
    public static bool Fits(Rect wall,Vector2 center,Vector2 size)
    {return center.x-size.x*.5f>wall.xMin+.03f&&center.x+size.x*.5f<wall.xMax-.03f&&center.y-size.y*.5f>wall.yMin+.03f&&center.y+size.y*.5f<wall.yMax-.03f;}
    public static Side Choose(bool rightSafe,bool leftSafe)=>rightSafe?Side.Right:leftSafe?Side.Left:Side.Unavailable;
    public static bool TryPlace(Pose anomaly,MRUKRoom room,out Pose result,out Side side,System.Func<Pose,bool> additionalClearance=null)
    {
        result=default;side=Side.Unavailable;
        if(!room)return false;
        MRUKAnchor wall=null;float distance=.3f;
        foreach(var candidate in room.WallAnchors)
        {
            Vector3 local=candidate.transform.InverseTransformPoint(anomaly.position);
            if(candidate.PlaneRect.HasValue&&candidate.PlaneRect.Value.Contains(new Vector2(local.x,local.y))&&Mathf.Abs(local.z)<distance){wall=candidate;distance=Mathf.Abs(local.z);}
        }
        if(!wall)return false;
        bool Safe(Pose pose)
        {
            if(additionalClearance!=null&&!additionalClearance(pose))return false;
            var local=wall.transform.InverseTransformPoint(pose.position);
            if(!Fits(wall.PlaneRect.Value,new Vector2(local.x,local.y),MRGuidancePanel.WorldSize))return false;
            if(room.IsPositionInSceneVolume(pose.position,MRGuidancePanel.WorldSize.magnitude*.5f))return false;
            foreach(var opening in room.Anchors)
            {
                if(!opening.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME|MRUKAnchor.SceneLabels.WINDOW_FRAME)||!opening.PlaneRect.HasValue)continue;
                var q=opening.transform.InverseTransformPoint(pose.position);var rect=opening.PlaneRect.Value;
                float marginX=MRGuidancePanel.WorldSize.x*.5f+.02f,marginY=MRGuidancePanel.WorldSize.y*.5f+.015f;
                rect.xMin-=marginX;rect.xMax+=marginX;rect.yMin-=marginY;rect.yMax+=marginY;
                if(Mathf.Abs(q.z)<.3f&&rect.Contains(new Vector2(q.x,q.y)))return false;
            }
            return true;
        }
        Pose right=Beside(anomaly,true),left=Beside(anomaly,false);
        side=Choose(Safe(right),Safe(left));result=side==Side.Right?right:left;return side!=Side.Unavailable;
    }
    public static Pose Failure(Transform eye)
    {
        Vector3 f=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;if(f.sqrMagnitude<.1f)f=Vector3.forward;
        return new Pose(eye.position+f*1.35f-Vector3.up*.12f,Quaternion.LookRotation(f,Vector3.up));
    }
}
