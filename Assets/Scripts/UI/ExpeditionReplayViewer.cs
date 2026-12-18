// Complete, step-by-step playback of the ACTUAL auto-battle event stream.
// The little tactical diagram is explicitly schematic: old BattleRecord
// contains decisions, actors, targets and outcomes, but NO world positions.
using UnityEngine;
using Sinbinder.Core;
using Sinbinder.Gameplay;

namespace Sinbinder.UI
{
    public sealed class ExpeditionReplayViewer : MonoBehaviour
    {
        private const float FrameSeconds = 1.1f;
        private const float TimelineRowHeight = 27f;
        private static ExpeditionReplayViewer _open;
        private static int _closedFrame = -1;
        public static bool IsOpen => _open != null;
        public static bool OwnsEscape => IsOpen || Time.frameCount == _closedFrame;
        private static bool _waitingForMapMouseUp;
        private static int _mapMouseUpFrame = -1;

        // uGUI can remember a press underneath the IMGUI overlay and turn
        // its later release into a click. Keep blocking through that release,
        // without making a second Escape wait for the mouse.
        public static bool BlocksMapClick
        {
            get
            {
                if (OwnsEscape) return true;
                if (_waitingForMapMouseUp && (!Input.GetMouseButton(0) || Input.GetMouseButtonDown(0)))
                {
                    _waitingForMapMouseUp = false;
                    if (Input.GetMouseButtonUp(0)) _mapMouseUpFrame = Time.frameCount;
                }
                return _waitingForMapMouseUp || Time.frameCount == _mapMouseUpFrame;
            }
        }

        public static void Open(ExpeditionReplayData data)
        {
            if (data?.Frames == null || data.Frames.Count == 0) return;
            // This is a modal, not a second playback session. A second click
            // must never replace the viewer or transfer its pause.
            if (OwnsEscape) return;
            var go = new GameObject("Просмотр полной записи экспедиции");
            _open = go.AddComponent<ExpeditionReplayViewer>();
            _open._data = data;
            _open._index = 0;
            _open._running = data.Frames.Count > 1;
            // Opening via the developer console must not leave live AOS
            // actions running underneath a full-screen historical replay.
            // When opened from MissionMapUI, that panel already owns pause.
            var pause = Sinbinder.Core.GamePauseController.Instance;
            if (pause != null && !pause.IsPaused && !pause.Halted)
            {
                pause.Pause();
                _open._ownsPause = true;
                _open._pauseStamp = pause.Stamp;
            }
            // Legacy traces have no AOS action code; preserve the old honest
            // schematic instead of pretending to animate unrecorded actions.
            bool recordedActions = false;
            foreach (var frame in data.Frames)
                if (frame != null && frame.Kind == ExpeditionReplayKind.CombatAction &&
                    !string.IsNullOrEmpty(frame.ActionCode))
                { recordedActions = true; break; }
            if (recordedActions)
            {
                try { _open._stage = new ExpeditionReplayStage3D(data); }
                catch (System.Exception error)
                {
                    Debug.LogWarning("[REPLAY] 3D reconstruction unavailable: " + error);
                    _open._stage?.Dispose();
                    _open._stage = null;
                }
            }
        }

        private ExpeditionReplayData _data;
        private ExpeditionReplayStage3D _stage;
        private int _index;
        private bool _running;
        private bool _ownsPause;
        private int _pauseStamp;
        private float _clock, _speed = 1f;
        private Vector2 _scroll, _detailsScroll;
        private GUIStyle _caption, _item;

        private void Update()
        {
            if (_data == null) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (!ReadPlaybackInput() && _running && _index < _data.Frames.Count - 1)
            {
                _clock += Time.unscaledDeltaTime * _speed;
                if (_clock >= FrameSeconds)
                {
                    _clock -= FrameSeconds;
                    _index++;
                    _detailsScroll = Vector2.zero;
                    if (_index == _data.Frames.Count - 1)
                    {
                        _running = false;
                        _clock = 0f;
                    }
                }
            }
            _stage?.Show(_index, _running ? Mathf.Clamp01(_clock / FrameSeconds) : 0.6f);
        }

        private bool ReadPlaybackInput()
        {
            if (Input.GetKeyDown(KeyCode.Home)) Seek(0);
            else if (Input.GetKeyDown(KeyCode.End)) Seek(_data.Frames.Count - 1);
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) Seek(_index - 1);
            else if (Input.GetKeyDown(KeyCode.RightArrow)) Seek(_index + 1);
            else if (Input.GetKeyDown(KeyCode.PageUp)) SeekCombat(-1);
            else if (Input.GetKeyDown(KeyCode.PageDown)) SeekCombat(1);
            else if (Input.GetKeyDown(KeyCode.Space)) TogglePlayback();
            else return false;
            return true;
        }

        private void Seek(int index)
        {
            _index = Mathf.Clamp(index, 0, _data.Frames.Count - 1);
            _detailsScroll = Vector2.zero;
            _running = false;
            _clock = 0f;
            _scroll.y = Mathf.Max(0f, (_index - 2) * TimelineRowHeight);
        }

        private void SeekCombat(int direction)
        {
            for (int index = _index + direction;
                 index >= 0 && index < _data.Frames.Count;
                 index += direction)
            {
                var frame = _data.Frames[index];
                if (frame != null && frame.Kind == ExpeditionReplayKind.CombatAction)
                {
                    Seek(index);
                    return;
                }
            }
        }

        private void TogglePlayback()
        {
            if (_data.Frames.Count <= 1) return;
            if (!_running && _index >= _data.Frames.Count - 1) Seek(0);
            _running = !_running;
            _clock = 0f;
        }

        private void OnDestroy()
        {
            _stage?.Dispose();
            _stage = null;
            // Only release a pause that THIS viewer acquired. An overlapping
            // court, pause menu, or mission panel keeps its own ownership.
            var pause = Sinbinder.Core.GamePauseController.Instance;
            if (_ownsPause && pause != null && pause.IsPaused &&
                pause.Stamp == _pauseStamp && !pause.Halted)
                pause.Resume();
            if (_open == this) _open = null;
        }

        private void Close()
        {
            if (_open != this) return;
            _closedFrame = Time.frameCount;
            _waitingForMapMouseUp = Input.GetMouseButton(0);
            _open = null;
            Destroy(gameObject);
        }

        private void OnGUI()
        {
            if (_open != this || _data == null || _data.Frames.Count == 0) return;
            float w = Mathf.Clamp(Screen.width - 40f, 430f, 1180f);
            float h = Mathf.Clamp(Screen.height - 40f, 355f, 760f);
            float left = (Screen.width - w) * 0.5f, top = (Screen.height - h) * 0.5f;

            GUI.Box(new Rect(left, top, w, h), "");
            if (_caption == null)
            {
                _caption = new GUIStyle(GUI.skin.label)
                    { fontSize = 19, fontStyle = FontStyle.Bold, wordWrap = true };
                _item = new GUIStyle(GUI.skin.label){fontSize=14,wordWrap=true};
            }
            GUI.Label(new Rect(left+15f, top+9f,w-170f,34f),
                Loc.T("ПОЛНЫЙ ПРОТОКОЛ")+" · "+_data.MissionName,_caption);
            if (GUI.Button(new Rect(left+w-142f,top+8f,130f,32f),Loc.T("Закрыть (Esc)")))
            {
                Close();
                return;
            }

            var frame = _data.Frames[_index];
            float mapWidth = Mathf.Min(w*0.58f,w-205f);
            float mapHeight = Mathf.Min(350f,h*0.48f);
            var mapRect=new Rect(left+15f,top+50f,mapWidth,mapHeight);
            if (_stage != null && _stage.Texture != null)
                GUI.DrawTexture(mapRect, _stage.Texture, ScaleMode.StretchToFill);
            else
                DrawSchematicMap(mapRect,frame);

            float sideX=mapRect.xMax+12f,sideW=Mathf.Max(150f,w-mapWidth-44f);
            GUI.Box(new Rect(sideX,top+50f,sideW,mapHeight),"");
            GUI.Label(new Rect(sideX+9f,top+58f,sideW-18f,85f),
                Loc.F("Событие {0} из {1}",_index+1,_data.Frames.Count)+"\n"+
                StageName(frame.Kind) +
                (frame.Round>0 ? "\n"+Loc.F("Ход AOS: {0}",frame.Round) : ""),_caption);
            // Recorded commentary can be long (especially in translations).
            // Keep it readable without truncating the actual outcome.
            var detailsRect = new Rect(sideX+9f, top+155f, sideW-18f, mapHeight-115f);
            var details = new GUIContent((string.IsNullOrEmpty(frame.Actor)?"":frame.Actor+": ") +
                frame.Description + ObservedEffect(frame));
            float detailsWidth = Mathf.Max(1f, detailsRect.width - 18f);
            float detailsHeight = _item.CalcHeight(details, detailsWidth);
            _detailsScroll = GUI.BeginScrollView(detailsRect, _detailsScroll,
                new Rect(0f, 0f, detailsWidth, detailsHeight));
            GUI.Label(new Rect(0f, 0f, detailsWidth, detailsHeight), details, _item);
            GUI.EndScrollView();

            string stageNote = _stage != null
                ? Loc.T("3D-показ всех записанных AOS-событий. Расстановка условная: автобой не хранит координаты.")
                : Loc.T("Схематическая хронология: точные координаты в старой записи отсутствуют.");
            var playbackNotes = new GUIContent(stageNote + "\n" +
                Loc.T("←/→: событие · PgUp/PgDn: бой · Home/End: начало/конец · Space: воспроизведение"));
            float notesY = top + 58f + mapHeight;
            float notesHeight = _item.CalcHeight(playbackNotes, w - 30f);
            GUI.Label(new Rect(mapRect.x, notesY, w - 30f, notesHeight), playbackNotes, _item);

            float y = notesY + notesHeight + 8f;
            float buttonW = Mathf.Min(150f, (w - 45f) / 6f);
            if(GUI.Button(new Rect(left+15f,y,buttonW,34f),"|<")) Seek(0);
            if(GUI.Button(new Rect(left+18f+buttonW,y,buttonW,34f),"< "+Loc.T("Назад")))
                Seek(_index - 1);
            if(GUI.Button(new Rect(left+21f+2*buttonW,y,buttonW,34f),_running?Loc.T("Приостановить"):Loc.T("Играть")))
                TogglePlayback();
            if(GUI.Button(new Rect(left+24f+3*buttonW,y,buttonW,34f),Loc.T("Вперёд")+ " >"))
                Seek(_index + 1);
            if (GUI.Button(new Rect(left+27f+4*buttonW,y,buttonW,34f),">|"))
                Seek(_data.Frames.Count - 1);
            if (GUI.Button(new Rect(left+30f+5*buttonW,y,buttonW,34f),"x"+_speed.ToString("0")))
                _speed=_speed>=4f?1f:_speed*2f;

            float logY=y+43f, logH=Mathf.Max(80f,top+h-logY-17f);
            const float rowH = TimelineRowHeight;
            var view=new Rect(left+15f,logY,w-30f,logH);
            var content=new Rect(0f,0f,view.width-22f,_data.Frames.Count*rowH+4f);
            _scroll=GUI.BeginScrollView(view,_scroll,content);
            int first=Mathf.Max(0,(int)(_scroll.y/rowH)-1);
            int last=Mathf.Min(_data.Frames.Count,first+(int)(logH/rowH)+5);
            for(int i=first;i<last;i++)
            {
                var step=_data.Frames[i];
                if(i==_index)
                    GUI.Box(new Rect(0f,i*rowH,content.width,rowH),"");
                string line=(i+1)+". "+StageName(step.Kind)+
                    (step.Round>0?" · "+Loc.F("Ход {0}",step.Round):"")+
                    (step.HasOutcome ? step.Resolved?" · "+Loc.T("исполнено"):" · "+Loc.T("без результата") : "")+
                    " · "+(string.IsNullOrEmpty(step.Actor)?"":step.Actor+": ")+step.Description;
                if(GUI.Button(new Rect(0f,i*rowH,content.width,rowH),line,GUI.skin.label))
                    Seek(i);
            }
            GUI.EndScrollView();
        }

        private void DrawSchematicMap(Rect rect,ExpeditionReplayFrame frame)
        {
            GUI.Box(rect,Loc.T("СХЕМА МАРШРУТА"));
            Rect ground=new Rect(rect.x+12f,rect.y+27f,rect.width-24f,rect.height-40f);
            GUI.DrawTexture(ground,Texture2D.whiteTexture,ScaleMode.StretchToFill);
            var previous=GUI.color;
            GUI.color=frame.Kind==ExpeditionReplayKind.CombatAction
                ? new Color(0.14f,0.19f,0.16f,0.99f)
                : new Color(0.18f,0.24f,0.2f,0.99f);
            GUI.DrawTexture(ground,Texture2D.whiteTexture);
            GUI.color=previous;

            // Deliberate schematic: the record does NOT contain meters.
            float progress=frame.Kind switch {
                ExpeditionReplayKind.Departure => 0.06f,
                ExpeditionReplayKind.March => 0.30f,
                ExpeditionReplayKind.Return => 0.07f,
                _ => 0.76f
            };
            float sx=ground.x+ground.width*0.15f;
            float ex=ground.x+ground.width*0.85f;
            float y=ground.y+ground.height*(1f-progress);
            GUI.Label(new Rect(sx-20f,ground.y+5f,140f,20f),Loc.T("Цель"));
            GUI.Label(new Rect(sx-20f,ground.yMax-24f,160f,20f),Loc.T("Выход / возврат"));
            var a=new Rect(sx,y-8f,22f,22f);
            GUI.color=new Color(0.28f,0.82f,0.91f);
            GUI.DrawTexture(a,Texture2D.whiteTexture);
            // A red marker is only a SYMBOL for an encounter in the source
            // log; peaceful route stages have no fabricated visible enemy.
            if(frame.Kind==ExpeditionReplayKind.CombatAction)
            {
                GUI.color=new Color(0.88f,0.32f,0.28f);
                GUI.DrawTexture(new Rect(ex-40f,ground.y+ground.height*0.23f,22f,22f),
                    Texture2D.whiteTexture);
            }
            GUI.color=previous;
            GUI.Label(new Rect(a.x+26f,a.y-2f,ground.width-60f,26f),
                frame.Kind==ExpeditionReplayKind.CombatAction
                ? frame.Actor : _data.Leader);
        }

        /// <summary>
        /// Displays immutable facts the AOS executor actually observed.
        /// Legacy saves have no outcome fields: do not claim a recorded
        /// failure merely because their default bool is false.
        /// </summary>
        private static string ObservedEffect(ExpeditionReplayFrame frame)
        {
            if(frame==null || frame.Kind!=ExpeditionReplayKind.CombatAction ||
               !frame.HasOutcome) return "";
            string result=frame.Resolved
                ? "\n"+Loc.T("Итог: действие действительно исполнено.")
                : "\n"+Loc.T("Итог: действие не дало подтверждённого эффекта.");
            if(!string.IsNullOrEmpty(frame.TargetName))
                result+="\n"+Loc.F("Цель: {0}.",frame.TargetName);
            if(frame.Damage>0f)
                result+="\n"+Loc.F("Реальная потеря HP: {0}.",frame.Damage.ToString("0.#"));
            if(frame.Healing>0f)
                result+="\n"+Loc.F("Реальное лечение: {0}.",frame.Healing.ToString("0.#"));
            if(frame.TargetKilled)
                result+="\n"+Loc.T("Гибель цели подтверждена.");
            return result;
        }

        private static string StageName(ExpeditionReplayKind stage) => stage switch
        {
            ExpeditionReplayKind.Departure => Loc.T("Выступление"),
            ExpeditionReplayKind.March => Loc.T("Маршрут"),
            ExpeditionReplayKind.CommandDecision => Loc.T("Решение командира"),
            ExpeditionReplayKind.CombatAction => Loc.T("Боевой эпизод"),
            ExpeditionReplayKind.Loot => Loc.T("Добыча"),
            ExpeditionReplayKind.Return => Loc.T("Возвращение"),
            _ => Loc.T("Событие")
        };
    }
}
