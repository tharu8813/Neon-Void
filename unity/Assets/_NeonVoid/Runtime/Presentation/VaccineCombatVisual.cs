using NeonVoid.Combat;
using NeonVoid.Combat.Projectiles;
using NeonVoid.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonVoid.Presentation
{
    /// <summary>Player presentation only. Does not move the actor, change its collider or aim a shot.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CombatActor), typeof(PlayerSimulationDriver), typeof(AutoAttacker))]
    public sealed class VaccineCombatVisual : MonoBehaviour
    {
        public const int MaxTrailPoints = 8;
        public const float TrailSeconds = 0.18f;
        public const float RecoilSeconds = 0.12f;
        private CombatActor _actor;
        private PlayerSimulationDriver _driver;
        private AutoAttacker _attacker;
        private Renderer _fallback;
        private bool _fallbackEnabled;
        private Transform _model, _body, _weapon;
        private Mesh _bodyMesh, _weaponMesh;
        private Material _modelMaterial, _trailMaterial;
        private LineRenderer _trail;
        private readonly Vector3[] _points = new Vector3[MaxTrailPoints];
        private int _pointCount;
        private float _trailUntil, _shotUntil, _moveUntil, _walkPhase;
        private Vector3 _shotDirection;

        public int TrailPointCount => _pointCount;
        public bool ModelVisible => _model != null && _model.gameObject.activeSelf;
        public float RecoilOffset { get; private set; }

        private void Awake()
        {
            _actor=GetComponent<CombatActor>();
            _driver=GetComponent<PlayerSimulationDriver>();
            _attacker=GetComponent<AutoAttacker>();
            _fallback=GetComponent<Renderer>();
            _fallbackEnabled=_fallback != null && _fallback.enabled;
        }

        private void OnEnable()
        {
            _driver.MotionResolved += OnMotion;
            _driver.Teleported += ResetEffects;
            _attacker.ShotFired += OnShot;
            _actor.Died += OnDeath;
            _actor.Revived += OnRevived;
        }

        private void OnDisable()
        {
            _driver.MotionResolved -= OnMotion;
            _driver.Teleported -= ResetEffects;
            _attacker.ShotFired -= OnShot;
            _actor.Died -= OnDeath;
            _actor.Revived -= OnRevived;
            ResetEffects();
            ShowModel(false);
        }

        private void Start() => Refresh();
        private void LateUpdate() => Refresh();

        private bool EnsureModel()
        {
            if (_model != null) return true;
            Shader modelShader=Resources.Load<Shader>("NeonVoidLandmarks");
            Shader trailShader=Resources.Load<Shader>("NeonVoidCombatCue");
            if (modelShader == null || trailShader == null)
            {
                Debug.LogError("Missing vaccine visual shader; retaining original body.",this);
                enabled=false; return false;
            }

            _modelMaterial=new Material(modelShader){name="Vaccine model (runtime)"};
            _trailMaterial=new Material(trailShader){name="Vaccine trail (runtime)"};
            _bodyMesh=VaccineVisualMesh.Body();
            _weaponMesh=VaccineVisualMesh.Weapon();
            _model=new GameObject("Vaccine visual").transform;
            _model.SetParent(transform,false);
            _body=Part("Armored shell",_bodyMesh);
            _weapon=Part("Dual rail weapon",_weaponMesh);
            var trailHost=new GameObject("Dash trail");
            trailHost.transform.SetParent(transform,false);
            _trail=trailHost.AddComponent<LineRenderer>();
            _trail.useWorldSpace=true;
            _trail.sharedMaterial=_trailMaterial;
            _trail.shadowCastingMode=ShadowCastingMode.Off;
            _trail.receiveShadows=false;
            _trail.widthMultiplier=0.26f;
            _trail.numCapVertices=2;
            _trail.enabled=false;
            return true;
        }

        private Transform Part(string label,Mesh mesh)
        {
            var go=new GameObject(label);
            go.transform.SetParent(_model,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=_modelMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            return go.transform;
        }

        private void ShowModel(bool visible)
        {
            if (_model != null) _model.gameObject.SetActive(visible);
            if (_fallback != null) _fallback.enabled=!visible && _fallbackEnabled;
        }

        private void OnShot(Vector3 direction)
        {
            if (!_actor.IsAlive) return;
            _shotDirection=direction;
            _shotUntil=Time.time+RecoilSeconds;
        }

        private void OnMotion(Vector3 from,Vector3 to,bool dash)
        {
            if (!_actor.IsAlive) return;
            float distance=Vector2.Distance(new Vector2(from.x,from.z),new Vector2(to.x,to.z));
            if (distance <= 0.0001f) return;
            _walkPhase+=distance*7f;
            _moveUntil=Time.time+0.09f;
            if (!dash) return;

            Vector3 lift=Vector3.down*0.32f;
            if (_pointCount==0 || (from+lift-_points[_pointCount-1]).sqrMagnitude>0.0001f)
                Append(from+lift);
            Append(to+lift);
            _trailUntil=Time.time+TrailSeconds;
        }

        private void Append(Vector3 p)
        {
            if (_pointCount==MaxTrailPoints)
            {
                for (int i=1;i<MaxTrailPoints;i++) _points[i-1]=_points[i];
                _pointCount--;
            }
            _points[_pointCount++]=p;
        }

        private void ResetEffects()
        {
            _pointCount=0; _trailUntil=0; _shotUntil=0; _moveUntil=0; _walkPhase=0;
            RecoilOffset=0f;
            if (_trail != null) _trail.enabled=false;
        }

        private void OnDeath(CombatActor actor) { ResetEffects(); ShowModel(false); }
        private void OnRevived(CombatActor actor) { ResetEffects(); }

        public void Refresh()
        {
            if (!isActiveAndEnabled || !_actor.IsAlive)
            {
                ResetEffects(); ShowModel(false); return;
            }
            if (!EnsureModel()) return;
            ShowModel(true);
            float now=Time.time;
            float bob=!PresentationOptions.ReducedMotion && now<_moveUntil && !_driver.IsDashing ? Mathf.Sin(_walkPhase)*0.035f : 0f;
            _body.localPosition=Vector3.up*bob;
            float recoil=Mathf.Clamp01((_shotUntil-now)/RecoilSeconds);
            RecoilOffset=PresentationOptions.ReducedMotion?0f:0.11f*recoil*recoil;
            // Parent follows normal aim. During recoil, show the direction actually fired.
            _weapon.localRotation=Quaternion.identity;
            if (recoil>0f && _shotDirection.sqrMagnitude>0.0001f)
                _weapon.rotation=Quaternion.LookRotation(_shotDirection,Vector3.up);
            _weapon.localPosition=Vector3.up*bob +
                transform.InverseTransformDirection(-_weapon.forward)*RecoilOffset;

            if (now>=_trailUntil || !PresentationOptions.Trails) _pointCount=0;
            _trail.enabled=_pointCount>=2;
            if (!_trail.enabled) return;
            _trail.positionCount=_pointCount;
            for (int i=0;i<_pointCount;i++) _trail.SetPosition(i,_points[i]);
            float fade=Mathf.Clamp01((_trailUntil-now)/TrailSeconds);
            _trail.startColor=new Color(0.30f,0.72f,1f,0.05f*fade);
            _trail.endColor=new Color(0.52f,0.98f,1f,0.65f*fade);
        }

        private void OnDestroy()
        {
            if (_model != null) Destroy(_model.gameObject);
            if (_trail != null) Destroy(_trail.gameObject);
            if (_bodyMesh != null) Destroy(_bodyMesh);
            if (_weaponMesh != null) Destroy(_weaponMesh);
            if (_modelMaterial != null) Destroy(_modelMaterial);
            if (_trailMaterial != null) Destroy(_trailMaterial);
        }
    }
}
