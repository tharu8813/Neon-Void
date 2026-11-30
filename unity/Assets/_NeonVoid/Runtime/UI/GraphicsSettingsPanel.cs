using System.Collections.Generic;
using NeonVoid.Presentation;
using NeonVoid.Progression.Save;
using UnityEngine;
using UnityEngine.UIElements;

namespace NeonVoid.UI
{
    /// <summary>Staged graphics settings with timed display rollback. No automatic file writes.</summary>
    public sealed class GraphicsSettingsPanel
    {
        public const float ConfirmSeconds=15f;
        private GraphicsSettingsStore _store;
        private GraphicsOptions _committed=new GraphicsOptions(), _draft, _preview;
        private bool _initialized, _pending;
        private readonly System.Func<double> _now;
        private double _deadline;
        private int _oldWidth,_oldHeight;
        private FullScreenMode _oldMode;
        private VisualElement _root,_controls;
        private Label _notice;
        private Button _apply,_confirm,_cancel;
        private string _message="";
        public bool Pending => _pending;

        public GraphicsSettingsPanel(System.Func<double> now = null)
        {
            _now = now ?? (() => Time.realtimeSinceStartupAsDouble);
        }

        public void Initialize(GlobalSettingsStore settings)
        {
            if(_initialized) return;
            _initialized=true;
            if(settings!=null)
            {
                _store=settings.GraphicsStore();
                if(!_store.Open()) _message=_store.Detail;
                _committed=_store.Current.Copy();
            }
            _draft=_committed.Copy();
            PresentationOptions.ApplyEngine(_committed,true);
        }

        public void Open(VisualElement root)
        {
            if(root==null || !_initialized) return;
            if(_root!=root)
            {
                Close();
                _root=root;
                root.Clear();
                _controls=new VisualElement();
                root.Add(_controls);
                _notice=new Label(); _notice.AddToClassList("graphics-notice"); root.Add(_notice);
                _apply=new Button(){text="적용"}; root.Add(_apply);
                _confirm=new Button(){text="변경 유지"}; root.Add(_confirm);
                _cancel=new Button(){text="이전 화면 복원"}; root.Add(_cancel);
                var apply=_apply; var confirm=_confirm; var cancel=_cancel;
                apply.clicked += () => { if(Owns(apply)) TryApply(_draft); };
                confirm.clicked += () => { if(Owns(confirm)) Confirm(); };
                cancel.clicked += () => { if(Owns(cancel) && _pending) Revert(); };
                Rebuild();
            }
            Refresh();
        }

        private void Rebuild()
        {
            if(_controls==null) return;
            _controls.Clear();
            Choice("화면 모드",new[]{"현재 유지","창 모드","테두리 없는 전체화면"},_draft.displayMode,i=>{
                _draft.displayMode=i;
                if(i==0) _draft.resolution=0;
                Rebuild();
            });
            var res=Choice("해상도",new[]{"현재 / 데스크톱","1280 × 720","1600 × 900","1920 × 1080","2560 × 1440"},_draft.resolution,i=>_draft.resolution=i);
            res.SetEnabled(_draft.displayMode!=0);
            int[] rates={0,30,60,120,144,240};
            Choice("최대 프레임",new[]{"제한 없음","30 FPS","60 FPS","120 FPS","144 FPS","240 FPS"},
                System.Array.IndexOf(rates,_draft.fps),i=>_draft.fps=rates[i]);
            Toggle("수직동기화 (켜면 FPS 제한보다 우선)",_draft.vsync,v=>_draft.vsync=v);
            Choice("그래픽 품질",new[]{"낮음","보통","높음"},_draft.quality,i=>_draft.quality=i);
            Choice("전투 효과 밀도",new[]{"낮음 · 8개","보통 · 16개","높음 · 24개"},_draft.effects,i=>_draft.effects=i);
            Toggle("피해량 숫자 표시",_draft.damageNumbers,v=>_draft.damageNumbers=v);
            Toggle("움직임 감소 (반동·잔상·피격 링·피해 숫자 이동)",_draft.reducedMotion,v=>_draft.reducedMotion=v);
            Toggle("큰 글씨 (주요 안내 및 전투 정보)",_draft.largeText,v=>_draft.largeText=v);
            Toggle("고대비 (주요 패널 배경 및 텍스트)",_draft.highContrast,v=>_draft.highContrast=v);
            _controls.Add(new Label("보스·함정·돌진 경고는 항상 표시됩니다."){pickingMode=PickingMode.Ignore});
            var reset=new Button(){text="그래픽 기본값"};
            reset.clicked += () =>
            {
                if(!Owns(reset) || _pending) return;
                _draft=new GraphicsOptions(); Rebuild();
            };
            _controls.Add(reset);
        }

        private DropdownField Choice(string label,string[] values,int index,System.Action<int> change)
        {
            var field=new DropdownField(label,new List<string>(values),Mathf.Max(0,index));
            field.RegisterValueChangedCallback(e=>
            {
                if(Owns(field) && !_pending && field.index>=0 && field.index<values.Length)
                    change(field.index);
            });
            _controls.Add(field);
            return field;
        }

        private void Toggle(string label,bool value,System.Action<bool> change)
        {
            var field=new Toggle(label){value=value};
            field.RegisterValueChangedCallback(e=>
            {
                if(Owns(field) && !_pending) change(e.newValue);
            });
            _controls.Add(field);
        }

        private bool Owns(VisualElement element)
        {
            if(_root==null || element==null || element.panel==null ||
                element.panel!=_root.panel || !element.enabledInHierarchy) return false;
            for(var current=element; current!=null; current=current.parent)
                if(ReferenceEquals(current,_root)) return true;
            return false;
        }

        /// <summary>Stage an independent copy. A display change is not saved until confirmed.</summary>
        public bool TryApply(GraphicsOptions requested)
        {
            if(_root==null || _pending || requested==null || !requested.Valid) return false;
            _draft=requested.Copy();
            _preview=_draft.Copy();
            if(_preview.SameDisplay(_committed))
            {
                PresentationOptions.ApplyEngine(_preview,false);
                return Commit();
            }
            _oldWidth=Screen.width; _oldHeight=Screen.height; _oldMode=Screen.fullScreenMode;
            _pending=true; _deadline=_now()+ConfirmSeconds;
            PresentationOptions.ApplyEngine(_preview,true);
            Refresh();
            return true;
        }

        public bool Confirm()
        {
            if(!_pending || _root==null) return false;
            // A queued click at or after the deadline is too late, even if the
            // next update has not yet run the timeout handler.
            if(_now()>=_deadline)
            {
                Revert();
                return false;
            }
            return Commit();
        }

        private bool Commit()
        {
            if(_store!=null && !_store.Save(_preview,out string detail))
            {
                Revert();
                _message="저장 실패 · 이전 설정 복원: "+detail;
                Refresh();
                return false;
            }

            _committed=_preview.Copy();
            _draft=_committed.Copy();
            _preview=null;
            _pending=false;
            _message=_store==null?"이번 실행에만 적용 (저장 미연결)":"그래픽 설정 저장 완료";
            Rebuild();
            Refresh();
            return true;
        }

        public void Revert()
        {
            if(!_initialized) return;
            bool display=_pending;
            _pending=false;
            _preview=null;
            PresentationOptions.ApplyEngine(_committed,false);
            if(display && !Application.isEditor)
                Screen.SetResolution(_oldWidth,_oldHeight,_oldMode);
            _draft=_committed.Copy();
            _message="이전 설정으로 복원했습니다.";
            Rebuild();
            Refresh();
        }

        public void Close()
        {
            if(_pending) Revert();
            else if(_draft!=null) _draft=_committed.Copy();
            _preview=null;
            // Retire the generated controls, including any callbacks captured
            // by the old root. Open will always build a fresh view.
            _root?.Clear();
            _root=_controls=null;
            _notice=null;
            _apply=_confirm=_cancel=null;
        }

        public void Tick()
        {
            if(!_pending) return;
            if(_now()>=_deadline) Revert();
            else Refresh();
        }

        private void Refresh()
        {
            if(_root==null) return;
            _controls.SetEnabled(!_pending);
            _apply.SetEnabled(!_pending);
            _confirm.style.display=_pending?DisplayStyle.Flex:DisplayStyle.None;
            _cancel.style.display=_pending?DisplayStyle.Flex:DisplayStyle.None;
            _notice.text=_pending?$"새 화면을 확인하세요 · {System.Math.Max(0,System.Math.Ceiling(_deadline-_now()))}초 후 복원":_message;
        }
    }
}
