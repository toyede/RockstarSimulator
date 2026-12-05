// In-memory checks for Unity Pipeline run_script. Contract() leaves the active tour,
// scores, save slots and the current scene untouched, including when called in Play Mode.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ContextStage;
using GameJamKit;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class FirstShowReview
{
    static void Check(bool ok, string label, List<string> checks)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks.Add(label);
    }
    static StageDefinition Stage(string id) => AssetDatabase.LoadAssetAtPath<StageDefinition>("Assets/Settings/Tour/Stage"+id+".asset");

    // Exercise the actual three-page menu, then render it through an isolated camera without
    // touching the currently displayed tour/ending or changing the Game View resolution.
    public static string Notebook()
    {
        if (CompendiumState.IsOpen) throw new InvalidOperationException("An actual guide is open; leave it alone.");
        var checks=new List<string>();
        var prev=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(1280,720,24);
        var camGo=new GameObject("FieldGuideProofCamera"){ hideFlags=HideFlags.HideAndDontSave };
        var cam=camGo.AddComponent<Camera>();
        cam.enabled=false; cam.orthographic=true; cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color32(27,22,35,255); cam.cullingMask=1<<31; cam.targetTexture=rt;
        var view=(PerformanceFieldGuide)null;
        try {
            PerformanceFieldGuide.Open(CompendiumOrigin.TourMap);
            view=UnityEngine.Object.FindFirstObjectByType<PerformanceFieldGuide>();
            Check(view!=null && CompendiumState.Origin==CompendiumOrigin.TourMap && !CompendiumState.HoldsGameplayPause,
                "map notebook opens without pausing the underlying tour",checks);
            var canvas=view.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=cam; canvas.planeDistance=2;
            foreach (var child in view.GetComponentsInChildren<Transform>(true)) child.gameObject.layer=31;
            var buttons=view.GetComponentsInChildren<Button>();
            var next=buttons.Single(x=>x.name=="Next");
            var film=view.GetComponentInChildren<RawImage>();
            var title=view.GetComponentsInChildren<Text>().Single(x=>x.name=="Topic");
            for(int i=0;i<3;i++)
            {
                Canvas.ForceUpdateCanvases();
                string id=new[]{"Cards","Fever","Requests"}[i];
                Check(film.enabled && film.texture!=null && film.texture.name=="Gig"+id &&
                    film.texture.width==1536 && film.texture.height==432 && !string.IsNullOrEmpty(title.text),
                    "real menu page "+(i+1)+" loads "+id+" and localized copy",checks);
                if (i==0)
                {
                    var frames=new List<string>();
                    var write=typeof(PerformanceFieldGuide).GetMethod("RenderFrame",BindingFlags.NonPublic|BindingFlags.Instance);
                    var clock=typeof(PerformanceFieldGuide).GetField("_clock",BindingFlags.NonPublic|BindingFlags.Instance);
                    for(int j=0;j<8;j++){clock.SetValue(view,(j+.1f)/2.5f);write.Invoke(view,null);frames.Add(film.uvRect.ToString());}
                    Check(frames.Distinct().Count()==8,"film addresses eight separate atlas frames",checks);
                    clock.SetValue(view,0f);write.Invoke(view,null);
                }
                cam.Render();
                RenderTexture.active=rt;
                var png=new Texture2D(1280,720,TextureFormat.RGB24,false);
                try {
                    png.ReadPixels(new Rect(0,0,1280,720),0,0);png.Apply();
                    var buffer=png.GetPixels32(); var sample=buffer[100*1280+100];
                    bool visible=false;for(int j=0;j<buffer.Length;j+=83)
                        if(Math.Abs(buffer[j].r-sample.r)>60){visible=true;break;}
                    Check(visible,"offscreen notebook has rendered content for "+id,checks);
                    string folder=System.IO.Path.Combine(Application.dataPath,"../Docs/FirstShowQA");
                    System.IO.Directory.CreateDirectory(folder);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,"Notebook"+id+".png"),png.EncodeToPNG());
                }finally{UnityEngine.Object.DestroyImmediate(png);}
                next.onClick.Invoke();
            }
            Check(film.texture.name=="GigCards","next wraps back to the first page",checks);
            buttons.Single(x=>x.name=="Previous").onClick.Invoke();
            Check(film.texture.name=="GigRequests","previous wraps to the last page",checks);
            buttons.Single(x=>x.name=="Close").onClick.Invoke();
            Check(!CompendiumState.IsOpen && !CompendiumState.HoldsGameplayPause,"close releases only the notebook",checks);
            return string.Join("\n",checks.Select(x=>"PASS "+x));
        } finally {
            if(view!=null){ if(CompendiumState.IsOpen)view.Close(); UnityEngine.Object.DestroyImmediate(view.gameObject); }
            RenderTexture.active=prev;cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
        }
    }
    // Run the real text presenters with an inactive HUD, so this cannot replace a user's run.
    public static string Hud()
    {
        var checks=new List<string>();
        const BindingFlags instance=BindingFlags.Instance|BindingFlags.NonPublic;
        var allow=typeof(AudiencePreferenceHoverController).GetMethod("RevealForStage",BindingFlags.Static|BindingFlags.NonPublic);
        bool Revealed(StageDefinition stage,bool augment)=>(bool)allow.Invoke(null,new object[]{stage,augment});
        Check(Revealed(Stage("01"),false),"opening fans are revealed without hover or augment",checks);
        Check(!Revealed(Stage("02"),false),"stage two drops the first-stage bonus",checks);
        Check(Revealed(Stage("02"),true) && Revealed(Stage("01"),true),"augment still reveals on either stage",checks);
        Check(!Revealed(null,false),"no stage does not grant a reveal",checks);
        var holder=new GameObject("Inactive HUD fixture",typeof(RectTransform)){hideFlags=HideFlags.HideAndDontSave};
        holder.SetActive(false);
        try {
            var value=new GameObject("Value",typeof(RectTransform),typeof(Text)).GetComponent<Text>();
            value.transform.SetParent(holder.transform,false);
            value.rectTransform.sizeDelta=new Vector2(130,56);
            var hud=holder.AddComponent<ScoreUI>();
            var t=typeof(ScoreUI);t.GetField("scoreText",instance).SetValue(hud,value);
            var show=t.GetMethod("SetOpeningGoal",instance);
            void Goal(int n,bool en)=>show.Invoke(hud,new object[]{n,en});
            Goal(5000,false);var goal=holder.transform.Find("OpeningShowGoal").GetComponent<Text>();
            Check(goal.enabled && goal.text.Contains("목표") && goal.text.Contains(5000.ToString("N0")) && !goal.raycastTarget,"opening target is readable in Korean and does not receive input",checks);
            Goal(6400,true);
            Check(goal.enabled && goal.text=="GOAL "+6400.ToString("N0"),"English target comes from the active goal, not a fixed number",checks);
            var e=new CardResolved{Role=CardRole.Normal, RawScore=45, ComboMultiplier=1.2f};
            t.GetMethod("OnCardScore",instance).Invoke(hud,new object[]{new CardScoreApplied(e,1,54)});
            var receipt=holder.transform.Find("CardScoreBreakdown").GetComponent<Text>();
            Check(receipt.enabled && receipt.text.Contains("+54") && !receipt.raycastTarget &&
                goal.rectTransform.anchoredPosition.y-receipt.rectTransform.anchoredPosition.y>=goal.rectTransform.rect.height,"score receipt is below the goal and neither blocks taps",checks);
            Goal(0,false);
            Check(!goal.enabled && receipt.rectTransform.anchoredPosition.y==goal.rectTransform.anchoredPosition.y,"later stages reclaim the goal line",checks);
            return string.Join("\n",checks.Select(x=>"PASS "+x));
        } finally {UnityEngine.Object.DestroyImmediate(holder);}
    }
    public static string Contract()
    {
        var checks=new List<string>();
        var original=TourRunManager.HasInstance ? TourRunManager.Instance.CurrentRun : null;
        var holder=new GameObject("Inactive FirstShowReview") {hideFlags=HideFlags.HideAndDontSave};
        holder.SetActive(false);
        try {
            var tour=holder.AddComponent<TourRunManager>(); // No Awake, StateChanged subscribers, or effects on the active singleton.
            var stages=new [] {Stage("01"),Stage("02"),Stage("03"),Stage("04"),Stage("05Boss")};
            Action<StageDefinition[]> start=seq=>{
                if (!tour.StartNewRun(seq,42) || !tour.SelectNode(tour.CurrentRun.map.startNodeId) || !tour.CompleteDialogue())
                    throw new InvalidOperationException("Fixture setup failed");
            };
            Action<bool> finish=ok=>{
                var node=tour.CurrentRun.CurrentNode;
                if (!tour.ReceiveStageResult(new StageResult{ stageId=node.stageId,nodeId=node.nodeId,score=57,cleared=ok }))
                    throw new InvalidOperationException("Result transition failed");
            };
            start(stages); finish(false);
            var failed=tour.CurrentRun;
            Check(tour.CanRetryOpeningShow && tour.RetryOpeningShow(),"first loss accepts retry",checks);
            Check(tour.CurrentRun!=failed && tour.CurrentRun.phase==RunPhase.Performance &&
                tour.CurrentStageDefinition==stages[0] && tour.CurrentRun.map.nodes.Count==5 &&
                tour.CurrentRun.stageResults.Count==0 && tour.CurrentRun.totalScore==0 &&
                tour.CurrentRun.ownedAugments.Count==0 && tour.CurrentRun.deck!=failed.deck,
                "retry creates a clean first performance with all five original stages",checks);
            Check(!tour.RetryOpeningShow() && failed.stageResults.Count==1,"double retry cannot duplicate the first result",checks);
            finish(false); Check(tour.ConfirmResult() && tour.CurrentRun.phase==RunPhase.Failed,"alternate button preserves the loss route",checks);
            start(stages); finish(true);
            Check(!tour.CanRetryOpeningShow && tour.ConfirmResult() && tour.CurrentRun.phase==RunPhase.Reward,"first clear still leads to reward",checks);
            start(stages.Skip(1).ToArray()); finish(false);
            Check(!tour.CanRetryOpeningShow && tour.ConfirmResult() && tour.CurrentRun.phase==RunPhase.Failed,"later losses have no first-show retry",checks);
            Check(original==(TourRunManager.HasInstance?TourRunManager.Instance.CurrentRun:null),"live tour untouched",checks);
            var formatter=typeof(ScoreUI).GetMethod("FormatCardReceipt",BindingFlags.Static|BindingFlags.NonPublic);
            Func<CardResolved,float,int,string> receipt=(c,m,d)=>(string)formatter.Invoke(null,new object[]{new CardScoreApplied(c,m,d)});
            var card=new CardResolved {RawScore=45,ComboMultiplier=1.2f,Role=CardRole.Normal};
            Check(receipt(card,1,54).EndsWith("+45 ×1.2 = +54"),"ordinary receipt uses card sum and applied delta",checks);
            card.RawScore=-15; card.ComboMultiplier=1;
            Check(receipt(card,1.5f,-22).EndsWith("-15 ×1 ×1.5 = -22"),"negative receipt shows signed rounded award and augment",checks);
            card.RawScore=0;
            Check(receipt(card,1,0).EndsWith("0 ×1 = 0"),"neutral reaction stays neutral",checks);
            card.Role=CardRole.Utility;
            Check(receipt(card,1,0)=="","utility clears the previous receipt",checks);
            card.PlayedDuringFever=true; card.FeverBonusScore=80;
            Check(receipt(card,1,80)=="FEVER +80 = +80","Fever shows the actual replacement score",checks);
            return string.Join("\n",checks.Select(x=>"PASS "+x));
        } finally { UnityEngine.Object.DestroyImmediate(holder); }
    }
}
