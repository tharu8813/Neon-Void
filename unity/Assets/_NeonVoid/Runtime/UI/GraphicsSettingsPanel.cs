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
        private GraphicsOptions _committed=new GraphicsOptions(), _draft;
        private bool _initialized, _pending;
        private float _deadline;
        private int _oldWidth,_oldHeight;
        private FullScreenMode _oldMode;
        private VisualElement _root,_controls;
        private Label _notice;
        private Button _apply,_confirm,_cancel;
        private string _message="";
        public bool Pending => _pending;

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
            if(root==null) return;
            if(_root!=root)
            {
                _root=root;
                root.Clear();
                _controls=new VisualElement();
                root.Add(_controls);
                _notice=new Label(); _notice.AddToClassList("graphics-notice"); root.Add(_notice);
                _apply=new Button(Apply){text="적용"}; root.Add(_apply);
                _confirm=new Button(Confirm){text="변경 유지"}; root.Add(_confirm);
                _cancel=new Button(Revert){text="이전 화면 복원"}; root.Add(_cancel);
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
            _controls.Add(new Button(()=>{_draft=new GraphicsOptions();Rebuild();}){text="그래픽 기본값"});
        }

        private DropdownField Choice(string label,string[] values,int index,System.Action<int> change)
        {
            var field=new DropdownField(label,new List<string>(values),Mathf.Max(0,index));
            field.RegisterValueChangedCallback(e=>change(field.index));
            _controls.Add(field);
            return field;
        }

        private void Toggle(string label,bool value,System.Action<bool> change)
        {
            var field=new Toggle(label){value=value};
            field.RegisterValueChangedCallback(e=>change(e.newValue));
            _controls.Add(field);
        }

        private void Apply()
        {
            if(_pending || !_draft.Valid) return;
            if(_draft.SameDisplay(_committed))
            {
                PresentationOptions.ApplyEngine(_draft,false);
                Commit();
                return;
            }
            _oldWidth=Screen.width; _oldHeight=Screen.height; _oldMode=Screen.fullScreenMode;
            _pending=true; _deadline=Time.unscaledTime+ConfirmSeconds;
            PresentationOptions.ApplyEngine(_draft,true);
            Refresh();
        }

        private void Confirm()
        {
            if(!_pending) return;
            Commit();
        }

        private void Commit()
        {
            if(_store!=null && !_store.Save(_draft,out string detail))
            {
                Revert();
                _message="저장 실패 · 이전 설정 복원: "+detail;
            }
            else
            {
                _committed=_draft.Copy();
                _pending=false;
                _message=_store==null?"이번 실행에만 적용 (저장 미연결)":"그래픽 설정 저장 완료";
            }
            Refresh();
        }

        public void Revert()
        {
            bool display=_pending;
            _pending=false;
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
            else if(_draft!=null) { _draft=_committed.Copy(); Rebuild(); }
        }

        public void Tick()
        {
            if(!_pending) return;
            if(Time.unscaledTime>=_deadline) Revert();
            else Refresh();
        }

        private void Refresh()
        {
            if(_root==null) return;
            _controls.SetEnabled(!_pending);
            _apply.SetEnabled(!_pending);
            _confirm.style.display=_pending?DisplayStyle.Flex:DisplayStyle.None;
            _cancel.style.display=_pending?DisplayStyle.Flex:DisplayStyle.None;
            _notice.text=_pending?$"새 화면을 확인하세요 · {Mathf.CeilToInt(_deadline-Time.unscaledTime)}초 후 복원":_message;
        }
    }
}
