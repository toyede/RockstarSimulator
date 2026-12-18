using System;
using System.Collections.Generic;

namespace ContextStage
{
    // Sessions follow audience IDs, not pooled actors. Never consume Unity's gameplay RNG.
    internal sealed class FanVoices
    {
        const int VoicesPerTaste = 8, LinesPerMood = 3, VenueLines = 5;
        readonly Random _rng = new Random();
        readonly Dictionary<AudienceId, Fan> _fans = new();
        readonly int[] _next = { -1, -1, -1 };

        sealed class Fan
        {
            public int Voice, Visits, LastContext = -1;
            public int LastCalm = -1, LastExcited = -1;
        }

        public void Clear()
        {
            _fans.Clear();
            for (int i = 0; i < _next.Length; ++i) _next[i] = -1;
        }

        public void Forget(AudienceDeparted e) => _fans.Remove(e.Audience.Id);

        public string Read(AudienceSnapshot snapshot)
        {
            var taste = snapshot.Preference;
            int group = (int)taste;
            if ((uint)group >= _next.Length) return "";
            if (!_fans.TryGetValue(snapshot.Id, out Fan fan))
            {
                if (_next[group] < 0) _next[group] = _rng.Next(VoicesPerTaste);
                fan = new Fan { Voice = _next[group] };
                _next[group] = (fan.Voice + 3) % VoicesPerTaste;
                _fans.Add(snapshot.Id, fan);
            }

            // Always lead with an actionable preference hint. Don't displace it in rehearsals.
            if (++fan.Visits % 2 == 0 && !TutorialFlow.IsRunning)
            {
                int context = GetContext(fan);
                if (context >= 0 && context != fan.LastContext)
                {
                    fan.LastContext = context;
                    return Format(Context[context], taste);
                }
            }

            bool hot = snapshot.Stage == AudienceEngagementStage.Excited;
            int last = hot ? fan.LastExcited : fan.LastCalm;
            int index = (group * VoicesPerTaste + fan.Voice) * 6 + (hot ? LinesPerMood : 0);
            int line = index + _rng.Next(last < 0 ? LinesPerMood : LinesPerMood - 1);
            if (last >= 0 && line >= last) ++line;
            if (hot) fan.LastExcited = line;
            else fan.LastCalm = line;
            return Format(Profiles[line], taste);

            int GetContext(Fan f)
            {
                float elapsed = PerformanceTimer.Elapsed;
                float left = PerformanceTimer.Duration - elapsed;
                if (FeverSystem.HasInstance && FeverSystem.Instance.IsActive) return f.Voice;
                if (left > 0 && left <= 10) return VoicesPerTaste + f.Voice;
                if (AudienceRosterSystem.HasInstance && snapshot.Engagement <=
                    AudienceRosterSystem.Instance.CalmUpperBound * .3f) return 2 * VoicesPerTaste + f.Voice;
                if (ComboSystem.HasInstance && ComboSystem.Instance.CurrentCombo >= 3 && f.Visits % 4 != 0)
                    return 3 * VoicesPerTaste + f.Voice;
                if (elapsed < 8 && f.Visits == 2) return 4 * VoicesPerTaste + f.Voice;
                int stage = StageRuntimeDirector.CurrentStage?.StageId switch
                {
                    "stage_01" => 0, "stage_02" => 1, "stage_03" => 2, "stage_04" => 3,
                    "stage_05_boss" => 4, _ => -1
                };
                return stage < 0 || f.Visits % 4 != 0 ? -1 :
                    5 * VoicesPerTaste + stage * VenueLines + (f.Voice + f.Visits / 4) % VenueLines;
            }
        }

        static string Format((string ko, string en) pair, CrowdPreference preference)
        {
            string text = GameLanguage.Pick(pair.ko, pair.en);
            int start = text.IndexOf('*'), end = text.LastIndexOf('*');
            if (start < 0 || end <= start) return text;
            string accent = preference == CrowdPreference.Mosh ? "#FF8164" :
                preference == CrowdPreference.Singalong ? "#C5A6FF" : "#8FF8E2";
            return text.Substring(0, start) + "<color=" + accent + ">" +
                text.Substring(start + 1, end - start - 1) + "</color>" + text.Substring(end + 1);
        }

        // Each profile: three calm prompts, then three excited reactions.
        static readonly (string ko, string en)[] Profiles =
        {
            // Chill: 야근족
            ("오늘은 *천천히* 좀 가자.", "*Easy* tonight. Long shift."),
            ("퇴근길엔 이 *박자*지.", "Love that *beat* after work."),
            ("야근 끝. 이제 *숨* 좀 돌리자.", "Off the clock. Let me *breathe*."),
            ("어깨 풀렸다. 이 *리듬* 뭐야?", "That *groove* fixed my back!"),
            ("막차? 이 *템포*면 한 곡 더.", "Last bus? One more at this *pace*."),
            ("사표 쓰는 상상 중. *신난다*.", "*Feels good*. Might quit my job."),
            // 평론가
            ("첫 *박*을 좀 들어 봅시다.", "Let me hear that first *beat*."),
            ("*여백*도 음악이거든요.", "Give it some *space*."),
            ("저음이 *또렷*하면 좋겠군.", "I like a *clear* low end."),
            ("이런 *완급*이라니, 꽤 하는데?", "Such *control*! I'm impressed."),
            ("지금 *베이스* 잘 들리죠?", "Hear that *bass* now?"),
            ("별 다섯. 이 *그루브*에 넷.", "Five stars. Four for that *groove*."),
            // 낭만파
            ("바람에 맞춰 *살랑살랑*.", "*Sway* with the breeze."),
            ("*느린* 곡 하나만 안 될까요?", "Just one *slow* one?"),
            ("저녁 공기엔 *산뜻한* 소리.", "A *soft* sound for this evening."),
            ("여기서 *춤*춰도 돼요?", "Mind if I *dance* right here?"),
            ("발끝이 *둥실* 떠올라요.", "I'm *floating* off the ground!"),
            ("오늘 밤을 이 *박자*에 담을래.", "I'll keep tonight in this *beat*."),
            // 시니컬
            ("스피커도 *쉴 틈*은 줘라.", "Give the speakers a *break*."),
            ("내 귀 아직 *멀쩡*하다?", "I can hear you just *fine*."),
            ("*쿵짝*만 맞아도 절반은 간다.", "Start by finding the *beat*."),
            ("나 안 신났어. *발*만 그래.", "I'm fine. It's just my *feet*."),
            ("하, 이 *박자*가 뭐라고.", "Damn. That *beat* got me."),
            ("좋다고 안 했다. *한 번 더*.", "Didn't say I liked it. *Again*."),
            // 조심스러운 초심자
            ("뒤에서 *살짝* 흔들어도 돼요?", "Can I *sway* back here?"),
            ("손뼉은 *언제* 치면 돼요?", "When do I *clap*?"),
            ("*작게* 들어도 좋을 것 같아요.", "It's nice even *quiet*."),
            ("저, 저도 *리듬* 탔어요!", "I found the *groove* too!"),
            ("이제 *박자* 안 놓쳐요!", "Not missing a *beat* now!"),
            ("앗, 저한테 *손짓*했어요?", "Oh! Is that my *cue*?"),
            // 오래된 팬
            ("옛날엔 *손뼉*부터 쳤지.", "We used to start with a *clap*."),
            ("*느긋하게*. 갈 길 멀어.", "*Take it easy*. Long way to go."),
            ("먼저 *고개*부터 끄덕여 봐.", "Just *nod* along, kid."),
            ("무릎아, 딱 *네 박자*만!", "Knees, give me *four beats*!"),
            ("내가 왕년에 이 *스텝*으로!", "I still got those *moves*!"),
            ("이 *장단*, 모를 리가 있나!", "I'd know that *beat* anywhere!"),
            // 데이트
            ("우리 둘이 *걷는 속도*로 해줘.", "Play at our *walking pace*."),
            ("말은 들리게 *살살* 부탁해.", "*Softly*. We're on a date."),
            ("어깨 좀 빌리게 *잔잔한* 거.", "A *slow* one. I'll lean on you."),
            ("우리 *발* 똑같이 움직여!", "Our *feet* are in sync!"),
            ("저기 봐. 너도 *들썩*이네?", "Look who's *grooving* too!"),
            ("이 *리듬*에 손잡아도 돼?", "May I take your hand for this *dance*?"),
            // 산책객
            ("잠깐만 듣고 갈게. *한 소절*만.", "Just *one bar*. Then I'm off."),
            ("발걸음 맞출 *박자* 좀 줘봐.", "Give me a *beat* to walk to."),
            ("어라, 저 *저음* 어디서 나지?", "Where's that *bass* coming from?"),
            ("한 바퀴 더 돌자. *박자* 맞춰서!", "One more lap to that *beat*!"),
            ("산책하다 *춤*을 다 추네!", "Walk turned into a *dance*!"),
            ("뭐야, 왜 집 앞까지 *둠칫*해!", "I'll *groove* all the way home!"),
            // Singalong: 노래방 단골
            ("저기, *마이크* 남아요?", "Any spare *mics*?"),
            ("이거 제 *애창곡*인데.", "This is *my song*."),
            ("*후렴* 전엔 물 한 모금.", "One sip before the *chorus*."),
            ("다음 곡도 *예약*할게요!", "Put me down for the *next song*!"),
            ("*고음*은 제가 찍겠습니다!", "I've got the *high note*!"),
            ("지금 나 몇 점? *백 점*?", "Rate my *vocals*! A hundred?"),
            // 열성 팬
            ("*응원법* 다 외워 왔거든!", "I learned the whole *chant*!"),
            ("*라쿤롤* 세 번 외치면 돼?", "Do I *chant* Raccoon Roll thrice?"),
            ("야, *떼창* 연습했지?", "We rehearsed the *chorus*, right?"),
            ("*라! 쿤! 롤!* 나 들려?!", "*RAC! COON! ROLL!* Hear me?!"),
            ("뒤에 있는 너도 *같이* 불러!", "You in the back! *Sing along*!"),
            ("이 목, *앵콜*까지 쓴다!", "Saving my voice for the *encore*!"),
            // 음치
            ("저 *음* 좀 낮춰 주실래요?", "Can we go a *step lower*?"),
            ("틀리면 옆에서 *크게* 불러줘.", "*Sing loud* if I go flat."),
            ("*박수*만 쳐도 껴 주나요?", "Can I just *clap* along?"),
            ("내 *음정* 아무도 못 들었지?!", "Nobody heard me go *flat*, right?!"),
            ("나도 방금 *화음* 넣은 거야!", "That was *harmony*! On purpose!"),
            ("틀려도 *같이* 틀리니까 좋다!", "We all missed it *together*!"),
            // 커플
            ("*둘이* 나눠 부르자.", "Let's make it a *duet*."),
            ("자기야, *내 파트* 어디부터야?", "Babe, when's *my part*?"),
            ("우리 손은 *후렴*에 들까?", "Hands up on the *chorus*?"),
            ("또 내 *파트*까지 불렀지!", "You sang *my part* again!"),
            ("우리가 *같이* 부른 첫 곡이야!", "Our first *duet*!"),
            ("나 봐. *입 모양* 똑같아!", "We're singing the *same words*!"),
            // 주목형
            ("*마이크* 여기로. 표정도 준비 끝.", "*Mic* here. Got my good side."),
            ("*손* 높이 든 사람 보이죠?", "See this *hand* up here?"),
            ("*독창* 구간도 있나요?", "Any room for a *solo*?"),
            ("자, 내 *목소리* 들려?!", "Can you hear *me* now?!"),
            ("엄마! 나 여기서 *노래*해!", "Mom! I'm *singing* up here!"),
            ("왜 다들 나보다 *잘 불러*?!", "Why can everyone *out-sing* me?!"),
            // 합창단
            ("윗*화음*은 누가 맡죠?", "Who's on *harmony*?"),
            ("같이 *숨* 마시고 들어가요.", "*Breathe* in together."),
            ("저쪽은 *낮은 파트* 해주세요.", "You take the *low part*."),
            ("세상에, 이 *화음* 들려요?!", "Oh, hear that *harmony*!"),
            ("뒷줄도 *한목소리*로!", "Back row, *all together*!"),
            ("좋아요! 끝까지 *길게*!", "Yes! *Hold that note*!"),
            // 회식 흥부자
            ("나 오늘 *한 곡*도 못 불렀어.", "Haven't sung *one song* yet."),
            ("*후렴*은 기억날 것 같아.", "Think I know the *chorus*."),
            ("물 좀 줘. *목* 좀 풀게.", "Water! Gotta warm up my *voice*."),
            ("몰라! 그냥 *라라라* 해!", "Who cares? Just go *la la la*!"),
            ("다들 내 *코러스* 해주네!", "You're all my *backing vocals*!"),
            ("내일 목 쉬면 *네 탓*이다!", "If I lose my *voice*, it's on you!"),
            // 수줍은 팬
            ("*입 모양*만 맞춰 볼게요.", "I'll just *mouth the words*."),
            ("옆에서 먼저 *불러* 주면요.", "If you *sing* first, maybe."),
            ("*손*만 살짝 들었는데 보이나?", "Can they see my *hand* up?"),
            ("나 방금 *소리* 냈어!", "I just *sang out loud*!"),
            ("한 번만 더 *같이* 해요!", "Let's *sing together* again!"),
            ("어? 내가 *제일 크게* 불렀어?", "Was I the *loudest* one?"),
            // Mosh: 메탈 마니아
            ("*기타* 볼륨 어디까지 올라가?", "How loud can that *guitar* go?"),
            ("저 *리프* 좀 더 긁어 봐.", "Dig into that *riff*."),
            ("내 귀엔 아직 *전주*인데?", "Still sounds like the *intro*."),
            ("이 *기타* 소리! 이거지!", "That *guitar tone*! That's it!"),
            ("*헤드뱅잉* 한 판 더!", "One more *headbang*!"),
            ("저 *리프*에 뼈가 울려!", "That *riff* shook my bones!"),
            // 헬스광
            ("목 *스트레칭* 끝. 언제 뛰지?", "Neck *stretched*. When do we jump?"),
            ("*스쿼트* 자세로 기다릴게.", "I'll wait in a *squat*."),
            ("몸 풀게 *드럼* 좀 세게!", "Hit the *drums*. Warm me up!"),
            ("점프 *열 개* 더 간다!", "*Ten* more jumps!"),
            ("이게 진짜 *유산소*지!", "Now that's *cardio*!"),
            ("아직 *한 세트* 남았다!", "Still got *one set* left!"),
            // 피트 단골
            ("*모쉬핏*은 이쪽에 열자.", "Let's open the *pit* here."),
            ("안경은 챙겼어? 곧 *뛴다*.", "Glasses safe? We're gonna *jump*."),
            ("앞줄, *자리* 좀 내 줘.", "Front row, make *room*."),
            ("넘어지면 *잡아 줘*!", "Pick each other *up*!"),
            ("양옆으로! *피트* 열린다!", "Move aside! *Pit*'s opening!"),
            ("그래, *한 바퀴* 더 돌아!", "Yes! One more *circle*!"),
            // 반항아
            ("금지라고? 더 *뛰고* 싶네.", "No *jumping*? Now I want to."),
            ("*얌전히* 보라는 건 아니지?", "You don't expect me to sit *still*?"),
            ("다들 *눈치*만 보고 있네.", "Who's gonna *start* this thing?"),
            ("*소음* 신고는 내가 받는다!", "I'll take the *noise* complaints!"),
            ("*펜스*까지 흔들어!", "Shake the *rails*!"),
            ("조용히 하랬지? *싫어*!", "Keep it down? *No way*!"),
            // 무표정
            ("*한 방* 정도는 기대 중.", "Waiting for the *big hit*."),
            ("아직 *두 발* 다 땅에 있다.", "Still got *both feet* down."),
            ("*솔로* 나오면 얘기해.", "Wake me for the *solo*."),
            ("*안경* 날아감. 만족.", "*Glasses* gone. Good."),
            ("방금 *공중*에 있었음.", "I was *airborne*. Briefly."),
            ("표정은 원래 이래. *계속*해.", "Face always looks like this. *More*."),
            // 드러머 지망생
            ("*킥* 한 번만 더 세게 쳐봐요.", "Hit the *kick* a little harder."),
            ("저 *스틱* 어디 거지?", "What *sticks* are those?"),
            ("*필인* 들어가면 따라 해봐야지.", "I'll copy that *fill*."),
            ("저 *드럼* 봐! 손이 몇 개야?!", "That *drummer*! How many hands?!"),
            ("내 허벅지가 *스네어*야!", "My thighs are the *snare*!"),
            ("기타랑 *킥*이 같이 터졌어!", "Guitar and *kick* hit together!"),
            // 첫 공연
            ("*모쉬핏*… 저도 들어가요?", "Can I join the *pit* too?"),
            ("언제 *점프*하는 거예요?", "When do we *jump*?"),
            ("*기타*가 원래 이렇게 커요?", "Is the *guitar* always this loud?"),
            ("이래서 다들 *뛰는구나*!", "So that's why you all *jump*!"),
            ("나 방금 *앞줄*까지 왔어요!", "I landed in the *front row*!"),
            ("신발 한 짝 없어도 *뛴다*!", "One shoe left. Still *jumping*!"),
            // 회사원
            ("오늘은 *넥타이* 좀 풀자.", "Let me *loosen* this tie."),
            ("*큰 소리* 좀. 업무 생각 안 나게.", "Make it *loud*. Drown out work."),
            ("팀장님도 여기서 *뛰시나*?", "Is that my boss in the *pit*?"),
            ("저기 팀장님 *날아간다*!", "There goes my boss, *flying*!"),
            ("월요일까지 *뛰어* 버려!", "Let's *jump* till Monday!"),
            ("야근 대신 *모쉬핏*이지!", "*Mosh pit* beats overtime!"),
        };

        static readonly (string ko, string en)[] Context =
        {
            // 피버
            ("*피버*다. 피로가 싹 날아가네.", "*Fever* just cured my burnout!"),
            ("이 정도 *열기*는 드문데.", "You don't get this *heat* often."),
            ("조명이 *금빛*으로 물들었어!", "The lights went *gold*!"),
            ("그래, 이게 *피버*란 거지?", "So this is *Fever*?"),
            ("저까지 *신나* 버렸어요!", "Now I'm *hyped* too!"),
            ("*열기* 한 번 대단하네!", "Now that's some *heat*!"),
            ("누구 손이야? *같이* 뛰자!", "Whose hand is that? *Jump* with me!"),
            ("*피버* 터졌다! 더 가자!", "*Fever*! Keep it up!"),
            // 종료 직전
            ("아직 *퇴장*하기 싫은데.", "Not ready to *leave* yet."),
            ("*마무리*가 제일 중요해요.", "Stick the *landing* now."),
            ("*마지막*은 길게 남을 거야.", "This *last bit* will stay with me."),
            ("설마 벌써 *끝*?", "Already *over*?"),
            ("*한 소절*만 더 안 돼요?", "Just *one more line*?"),
            ("*끝인사*는 미뤄 둬!", "Save the *goodbye* for later!"),
            ("잠깐, *앙코르* 할 거지?", "Hey, we get an *encore*, right?"),
            ("*마지막* 힘까지 다 써!", "Give it one *last* push!"),
            // 호응 저조
            ("이만 *집*에 갈까…", "Might head *home*..."),
            ("아직 기다릴 *이유*가 있나요?", "Give me a reason to *stay*."),
            ("마음이 좀 *멀어졌어*.", "I'm *drifting* away."),
            ("슬슬 *나갈* 때가 됐군.", "Time for the *exit*."),
            ("저… *뒤*로 가도 되죠?", "I'll slip to the *back*, okay?"),
            ("*한 번*만 더 들어 보자고.", "I'll give it *one more* try."),
            ("우리 *다른 데* 갈까?", "Shall we go *somewhere else*?"),
            ("*발길* 돌리기 직전이야!", "I'm about to *walk*!"),
            // 연속 성공
            ("*끊김*이 없으니 푹 빠지네.", "That *flow* is hypnotic."),
            ("*호흡*이 아주 좋아요.", "Lovely *timing*."),
            ("흐름이 *물*처럼 이어져.", "Flows like *water*."),
            ("오, 이번에도 *성공*?", "Another *hit*?"),
            ("저도 계속 *따라갈게요*.", "I'll *keep up* with you."),
            ("이대로 *쭉* 가는 거야!", "Keep this *streak* going!"),
            ("봐, 또 *맞았어*!", "Look! They *nailed* it again!"),
            ("기세 좋다. *몰아쳐*!", "On a *roll*! Push it!"),
            // 오프닝
            ("*첫 곡*은 여기서 듣자.", "Let's hear the *opener* here."),
            ("*도입부*부터 들어볼까요?", "Let's hear that *intro*."),
            ("이 *시작*을 기억해 둬야지.", "Remember this *first moment*."),
            ("*첫인상*이 오래 간다?", "*First impressions* last."),
            ("이제 *시작*인가요?", "Are they *starting* now?"),
            ("*첫 박* 놓치지 마!", "Don't miss the *first beat*!"),
            ("우리 *제때* 왔네!", "Just in *time*!"),
            ("*출발*부터 달려!", "Hit it from the *start*!"),
            // 골목
            ("*가로등* 밑이 명당이네.", "Best spot's under the *lamp*."),
            ("여기 *골목*에 공연장이 있었나?", "A venue in this *alley*?"),
            ("이 길로 *퇴근*하길 잘했다.", "Glad I took this *route home*."),
            ("지나가다가 *멈췄어*.", "I was walking by. Then I *stopped*."),
            ("기타 *케이스*에 동전 넣어도 돼?", "Coins go in that *guitar case*?"),
            // 라이브홀
            ("*지하*까지 내려온 보람이 있네.", "Worth the trip *downstairs*."),
            ("*벽*까지 울리는데?", "Even the *walls* shake here."),
            ("여긴 *앞줄*이 손에 닿네.", "The *front row* is so close."),
            ("*앰프* 옆은 내 자리야.", "That spot by the *amp* is mine."),
            ("오늘 *조명* 누가 잡았대?", "Who's on *lights* tonight?"),
            // 페스티벌
            ("*푸드트럭* 줄 포기하고 왔어!", "Skipped the *food truck* for this!"),
            ("*깃발* 뒤에서도 잘 보여!", "Great view past the *flags*!"),
            ("*돗자리* 펴길 잘했어.", "Glad I brought a *blanket*."),
            ("여기서 *해* 지는 것도 보이네.", "We can see the *sunset* here."),
            ("다른 *무대*는 잠깐 잊자!", "Forget the other *stages* for now!"),
            // 방송국
            ("저 *카메라* 돌아가요?", "Is that *camera* rolling?"),
            ("저도 *방송*에 나오나요?", "Will I be *on TV*?"),
            ("엄마한테 *녹화*해 달랬어!", "Mom's *recording* this!"),
            ("*방청권* 구하느라 고생했지.", "These *tickets* were hard to get."),
            ("*진행자*도 발 구르는데?", "Even the *host* is tapping along!"),
            // 스타디움
            ("여기까지 *함성*이 밀려와!", "That *roar* made it all the way here!"),
            ("두 *무대* 보느라 목 아파!", "Two *stages*. One sore neck!"),
            ("*라쿤롤*, 여기서도 보여!", "I see you, *Raccoon Roll*!"),
            ("오늘 이 *경기장* 누가 가져갈까?", "Who takes the *stadium* tonight?"),
            ("저쪽 *팬*도 여기 보는데?", "Their *fans* are looking this way!"),
        };
    }
}
