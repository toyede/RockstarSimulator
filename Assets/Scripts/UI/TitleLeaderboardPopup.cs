using System.Collections;
using System.Collections.Generic;
using GameJamKit;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>Title 씬에서 서버 TOP 10을 조회해 한 화면에 표시한다.</summary>
    public sealed class TitleLeaderboardPopup : UIPopup
    {
        const int DisplayCount = 10;
        const string ClickSoundId = "ui_click";

        [SerializeField] Text leaderboardText;

        Coroutine _refreshRoutine;
        int _refreshVersion;

        protected override void Awake()
        {
            if (leaderboardText == null)
                leaderboardText = FindLeaderboardText();

            base.Awake();
        }

        protected override void OnOpen()
        {
            Refresh();
        }

        protected override void OnClose()
        {
            _refreshVersion++;
            if (_refreshRoutine == null) return;

            StopCoroutine(_refreshRoutine);
            _refreshRoutine = null;
        }

        public void OnClickClose()
        {
            Sound.Play(ClickSoundId);
            Close();
        }

        public void Refresh()
        {
            if (leaderboardText == null) return;

            ClearRows();
            RoadKit.Place(leaderboardText,0,60,1052,260);
            leaderboardText.alignment=TextAnchor.MiddleCenter;
            int version = ++_refreshVersion;
            if (!RemoteLeaderboardClient.IsConfigured)
            {
                RenderRecords(LeaderboardStore.GetAll(), GameLanguage.Pick("로컬 랭킹 TOP 10", "LOCAL TOP 10"));
                return;
            }

            leaderboardText.text = GameLanguage.Pick("전체 랭킹 TOP 10\n\n랭킹을 불러오는 중...", "GLOBAL TOP 10\n\nLoading rankings...");
            if (_refreshRoutine != null)
                StopCoroutine(_refreshRoutine);
            _refreshRoutine = StartCoroutine(RefreshRemote(version));
        }

        IEnumerator RefreshRemote(int version)
        {
            bool succeeded = false;
            List<ScoreRecord> records = null;

            yield return RemoteLeaderboardClient.GetTopScores(
                DisplayCount,
                (success, result) =>
                {
                    succeeded = success;
                    records = result;
                });

            _refreshRoutine = null;
            if (version != _refreshVersion) yield break;

            if (succeeded && records != null)
            {
                RenderRecords(records, GameLanguage.Pick("전체 랭킹 TOP 10", "GLOBAL TOP 10"));
                yield break;
            }

            RenderRecords(
                LeaderboardStore.GetAll(),
                GameLanguage.Pick("서버 연결 실패 · 로컬 랭킹 TOP 10", "OFFLINE · LOCAL TOP 10"));
        }

        readonly System.Collections.Generic.List<GameObject> _rows=new();

        void ClearRows()
        {
            foreach(var row in _rows) if(row){row.SetActive(false);Destroy(row);}
            _rows.Clear();
        }

        void RenderRecords(IReadOnlyList<ScoreRecord> records,string heading)
        {
            ClearRows();
            var root=leaderboardText.transform.parent;
            RoadKit.Place(leaderboardText,0,346,1030,64);
            leaderboardText.alignment=TextAnchor.MiddleCenter;
            leaderboardText.text=heading;
            leaderboardText.color=RoadKit.Gold;
            int count=Mathf.Min(records?.Count??0,DisplayCount);
            void Cell(Transform parent,string value,int x,int width,TextAnchor alignment,Color color)
            {
                var t=TourPrototypeUIFactory.CreateText(parent,"Column",28,alignment,color);
                t.text=value;t.font=leaderboardText.font;t.supportRichText=false;
                t.resizeTextForBestFit=true;t.resizeTextMinSize=16;t.resizeTextMaxSize=28;
                t.raycastTarget=false;
                RoadKit.Place(t,x,0,width,42);
            }
            if(count==0)
            {
                RoadKit.Place(leaderboardText,0,45,1080,260);
                leaderboardText.text=heading+"\n\n"+GameLanguage.Pick("아직 등록된 기록이 없습니다.","No scores yet.");
                return;
            }
            for(int i=0;i<count;i++)
            {
                var r=records[i];
                var row=RoadKit.Add(root,i<3?"O11h":"O11",1052,60,0,258-i*65,3);
                _rows.Add(row.gameObject);
                Cell(row.transform,(i+1).ToString("00"),-429,130,TextAnchor.MiddleCenter,i<3?RoadKit.Gold:RoadKit.Cream);
                Cell(row.transform,RemoteLeaderboardClient.NormalizePlayerName(r?.playerName),-86,486,TextAnchor.MiddleLeft,RoadKit.Cream);
                Cell(row.transform,(r?.score??0).ToString("N0"),329,290,TextAnchor.MiddleRight,RoadKit.Cream);
            }
        }

        Text FindLeaderboardText()
        {
            Text[] texts = GetComponentsInChildren<Text>(true);
            Text best = null;
            float bestArea = -1f;

            for (int i = 0; i < texts.Length; i++)
            {
                Text candidate = texts[i];
                if (candidate.GetComponentInParent<Button>() != null) continue;

                Rect rect = candidate.rectTransform.rect;
                float area = Mathf.Abs(rect.width * rect.height);
                if (area <= bestArea) continue;

                best = candidate;
                bestArea = area;
            }

            return best;
        }
    }
}
