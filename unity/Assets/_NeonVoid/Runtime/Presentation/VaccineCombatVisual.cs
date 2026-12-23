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
        private Transform _halo;
        private Mesh _bodyMesh, _weaponMesh, _haloMesh;
        private Material _trailMaterial;
        private MeshRenderer _bodyRenderer, _weaponRenderer, _haloRenderer;
        private MaterialPropertyBlock _look;
        private Vector3 _lastPosition, _velocity;
        private float _flash, _dashStretch, _clock;

        private const float LeanDegrees = 15f;
        private const float GroundGlowUnits = 1.15f;
        private static readonly int FlashId = Shader.PropertyToID("_Flash");
        private static readonly int GlowTintId = Shader.PropertyToID("_GlowTint");
        private static readonly Color Signal = new Color(0.28f, 0.86f, 1f);
        private static readonly Color Wounded = new Color(1f, 0.42f, 0.45f);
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
            _actor.DamageTaken += OnDamage;
            NeonVfx.AddGlow(transform, GroundGlowUnits, Signal);
        }

        private void OnDamage(CombatActor actor, DamageOutcome outcome)
        {
            if (!outcome.Nullified && (outcome.HealthRemoved > 0f || outcome.ShieldAbsorbed > 0f)) _flash = 1f;
        }

        private void OnDisable()
        {
            _driver.MotionResolved -= OnMotion;
            _driver.Teleported -= ResetEffects;
            _attacker.ShotFired -= OnShot;
            _actor.Died -= OnDeath;
            _actor.Revived -= OnRevived;
            _actor.DamageTaken -= OnDamage;
            NeonVfx.RemoveGlow(transform);
            ResetEffects();
            ShowModel(false);
        }

        private void Start() => Refresh();
        private void LateUpdate() => Refresh();

        private bool EnsureModel()
        {
            if (_model != null) return true;
            Material modelMaterial=NeonModelMaterial.Shared;
            Shader trailShader=Resources.Load<Shader>("NeonVoidCombatCue");
            if (modelMaterial == null || trailShader == null)
            {
                Debug.LogError("Missing vaccine visual shader; retaining original body.",this);
                enabled=false; return false;
            }

            _trailMaterial=new Material(trailShader){name="Vaccine trail (runtime)"};
            _bodyMesh=VaccineVisualMesh.Body();
            _weaponMesh=VaccineVisualMesh.Weapon();
            _model=new GameObject("Vaccine visual").transform;
            _model.SetParent(transform,false);
            _body=Part("Armored shell",_bodyMesh);
            _weapon=Part("Dual rail weapon",_weaponMesh);
            _bodyRenderer=_body.GetComponent<MeshRenderer>();
            _weaponRenderer=_weapon.GetComponent<MeshRenderer>();
            _haloMesh=VaccineVisualMesh.Halo();
            _halo=Part("Firewall halo",_haloMesh);
            // Beside the model rather than in it: the halo keeps level while the body leans.
            _halo.SetParent(transform,false);
            _haloRenderer=_halo.GetComponent<MeshRenderer>();
            _haloRenderer.shadowCastingMode=ShadowCastingMode.Off;
            _look=new MaterialPropertyBlock();
            _lastPosition=transform.position;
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
            renderer.sharedMaterial=NeonModelMaterial.Shared;
            renderer.shadowCastingMode=ShadowCastingMode.On;
            renderer.receiveShadows=true;
            return go.transform;
        }

        private void ShowModel(bool visible)
        {
            if (_model != null) _model.gameObject.SetActive(visible);
            if (_halo != null) _halo.gameObject.SetActive(visible);
            if (_fallback != null) _fallback.enabled=!visible && _fallbackEnabled;
        }

        private void OnShot(Vector3 direction)
        {
            if (!_actor.IsAlive) return;
            _shotDirection=direction;
            _shotUntil=Time.time+RecoilSeconds;
            if (direction.sqrMagnitude>0.0001f)
                NeonVfx.Muzzle(transform.position+direction.normalized*1.02f,direction.normalized,Signal);
        }

        private void OnMotion(Vector3 from,Vector3 to,bool dash)
        {
            if (!_actor.IsAlive) return;
            float distance=Vector2.Distance(new Vector2(from.x,from.z),new Vector2(to.x,to.z));
            if (distance <= 0.0001f) return;
            _walkPhase+=distance*7f;
            _moveUntil=Time.time+0.09f;
            if (!dash) return;
            if (_dashStretch<=0.2f)
                NeonVfx.Floor(FloorEffect.Shockwave,from,1.5f,Signal,0.28f);
            _dashStretch=1f;
            NeonVfx.DashWake(from,to,Signal);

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

        private void OnDeath(CombatActor actor)
        {
            NeonVfx.Defeat(transform.position, Signal, 1.3f, major: true);
            NeonPostProcessing.SetDanger(0f);
            ResetEffects(); ShowModel(false);
        }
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
            Pose();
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

        /// <summary>Lean, dash stretch, hit flash and the halo. Never touches the actor's transform.</summary>
        private void Pose()
        {
            bool still=PresentationOptions.ReducedMotion;
            float dt=Time.deltaTime;
            _clock+=still?0f:dt;
            if (dt>0.0001f)
            {
                Vector3 moved=transform.position-_lastPosition; moved.y=0f;
                Vector3 velocity=moved.sqrMagnitude>9f?Vector3.zero:moved/dt;
                _velocity=Vector3.Lerp(_velocity,velocity,1f-Mathf.Exp(-13f*dt));
                _lastPosition=transform.position;
            }
            _flash=Mathf.Max(0f,_flash-dt/0.14f);
            _dashStretch=Mathf.Max(0f,_dashStretch-dt/0.16f);

            float speed=_velocity.magnitude;
            Quaternion lean=Quaternion.identity;
            if (!still && speed>0.05f)
                lean=Quaternion.AngleAxis(Mathf.Min(1f,speed/6f)*LeanDegrees,Vector3.Cross(Vector3.up,_velocity/speed));
            _model.rotation=lean*transform.rotation;
            float stretch=still?0f:_dashStretch;
            _model.localScale=new Vector3(1f-0.14f*stretch,1f-0.18f*stretch,1f+0.10f*stretch);

            float health=_actor.Health.Max>0f?_actor.Health.Current/_actor.Health.Max:1f;
            float danger=Mathf.InverseLerp(0.42f,0.12f,health);
            NeonPostProcessing.SetDanger(danger);
            _look.SetFloat(FlashId,_flash*(still?0.25f:0.5f));
            _look.SetColor(GlowTintId,Color.Lerp(Color.white,Wounded,danger));
            _bodyRenderer.SetPropertyBlock(_look);
            _weaponRenderer.SetPropertyBlock(_look);
            _haloRenderer.SetPropertyBlock(_look);
            _halo.localPosition=Vector3.down*0.14f;
            // Counter the body's aim so the halo turns at its own steady rate.
            _halo.rotation=Quaternion.Euler(0f,Mathf.Repeat(_clock*(70f+260f*stretch),360f),0f);
            float open=1f+0.16f*stretch+0.05f*_flash;
            _halo.localScale=new Vector3(open,1f,open);
        }

        private void OnDestroy()
        {
            if (_halo != null) Destroy(_halo.gameObject);
            if (_haloMesh != null) Destroy(_haloMesh);
            if (_model != null) Destroy(_model.gameObject);
            if (_trail != null) Destroy(_trail.gameObject);
            if (_bodyMesh != null) Destroy(_bodyMesh);
            if (_weaponMesh != null) Destroy(_weaponMesh);
            if (_trailMaterial != null) Destroy(_trailMaterial);
        }
    }
}
