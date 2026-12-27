using UnityEngine;

namespace LOP
{
    // StageEffects가 정한 카메라 자세에서 선수의 발을 배경의 트랙/단상에 맞춘다.
    [DefaultExecutionOrder(100)]
    public sealed class LobbyBackdrop : MonoBehaviour
    {
        /// <summary>발밑 그림자를 그릴 수 있는 선수 수 — 셰이더의 _Stands 칸 수와 같다.</summary>
        public const int MaxStands = 6;

        /// <summary>카메라에서 배경 그림까지의 거리(m). 선수는 늘 이보다 앞에 선다.</summary>
        public const float PanelDistance = 7f;

        //  달려 나갈 때 그림을 키우는 중심 — 낮 배경의 문 한가운데.
        private static readonly Vector2 Door = new Vector2(.5f, .48f);
        //  그림 속 바닥이 끝없이 멀어질 때 닿는 높이(화면 비율). 작아진 만큼 발이 여기로 다가간다.
        private const float Horizon = .52f;

        private float _zoom = 1f, _shrink = 1f;

        private readonly Vector4[] _stands = new Vector4[MaxStands];
        private Camera _camera;
        private GameObject _panel;
        private Material _material;
        private Texture2D _day, _night;
        private bool _ranked;
        private float _originalFov;

        public bool Init(Camera cam)
        {
            _day = Resources.Load<Texture2D>("LobbyArt/Day");
            _night = Resources.Load<Texture2D>("LobbyArt/Night");
            var shader = Resources.Load<Shader>("LobbyArt/Backdrop");
            if (!cam || !_day || !_night || !shader) return false;
            _camera = cam;
            _originalFov = cam.fieldOfView;
            _panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(_panel.GetComponent<Collider>());
            _panel.transform.SetParent(cam.transform, false);
            _panel.transform.localPosition = Vector3.forward * PanelDistance;
            _material = new Material(shader);
            _material.SetVector("_Zoom", new Vector4(Door.x, Door.y, 1f, 0f));
            ResetStands();
            var renderer = _panel.GetComponent<Renderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return true;
        }

        public void SetRanked(bool ranked)
        {
            _ranked = ranked;
            _material.mainTexture = ranked ? _night : _day;
        }

        /// <summary>발밑 그림자 자리 — x는 화면 가로(0~1), scale은 선수 크기(0이면 그리지 않는다).</summary>
        public void SetStand(int index, float x, float scale)
        {
            if (index >= MaxStands) return;
            _stands[index] = new Vector4(x, scale, 0f, 0f);
            _material.SetVectorArray("_Stands", _stands);
        }

        /// <summary>가운데 한 명(평소 로비).</summary>
        public void ResetStands()
        {
            for (int i = 0; i < MaxStands; i++) SetStand(i, .5f, i == 0 ? 1f : 0f);
        }

        /// <summary>발이 놓일 화면 자리(x·y, 0~1)와 카메라에서의 깊이(z). 멀어지면 작아 보이므로 크기는 깊이로만 준다.</summary>
        public static Vector3 RunOutViewport(float baseline, float depth, float zoom, float shrink)
        {
            float onFloor = Horizon - (Horizon - baseline) * shrink;
            return new Vector3(.5f, Door.y + (onFloor - Door.y) * zoom, depth / (zoom * shrink));
        }

        /// <summary>달려 나가는 중 — 그림을 문 쪽으로 키우고, 그림 속 바닥에 맞는 선수의 발 자리를 돌려준다.</summary>
        public Vector3 SetRunOut(float zoom, float shrink)
        {
            _zoom = zoom;
            _shrink = shrink;
            _material.SetVector("_Zoom", new Vector4(Door.x, Door.y, zoom, 0f));
            float depth = _camera.WorldToViewportPoint(LobbyPlayer.StandPosition).z;
            var feet = RunOutViewport(_camera.WorldToViewportPoint(LobbyPlayer.StandPosition).y, depth, zoom, shrink);
            SetStand(0, feet.x, zoom * shrink);
            return _camera.ViewportToWorldPoint(feet);
        }

        public void ResetRunOut()
        {
            _zoom = _shrink = 1f;
            _material.SetVector("_Zoom", new Vector4(Door.x, Door.y, 1f, 0f));
            ResetStands();
        }

        private void LateUpdate()
        {
            if (!_panel || !_camera) return;
            var cam = _camera;
            var safe = UI.SafeArea.CurrentPixels();
            float bottom = safe.yMin / Mathf.Max(1, Screen.height);
            float top = 1f - safe.yMax / Mathf.Max(1, Screen.height);
            float panelHeight = Mathf.Max(1080f, 1920f / cam.aspect);
            float baseline = bottom + 332f / panelHeight;
            // 단상 상단(텍스처 아래에서 29%)을 발밑에 고정한다.
            _material.SetFloat("_Podium", _ranked ? baseline - .31f : 0f);
            float room = Mathf.Clamp(1f - baseline - top - (_ranked ? .12f : .065f), .38f, .69f);
            float scale = room / .67f;
            cam.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(15f * Mathf.Deg2Rad) / scale) * Mathf.Rad2Deg;
            float height = 2f * _panel.transform.localPosition.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _panel.transform.localScale = new Vector3(cam.aspect * height, height, 1f);
            var feet = LobbyPlayer.StandPosition;
            float depth = cam.WorldToViewportPoint(feet).z;
            var anchor = new Vector3(.5f, baseline, depth);
            _material.SetVector("_Foot", new Vector4(anchor.x, RunOutViewport(baseline, depth, _zoom, _shrink).y, cam.aspect, scale));
            cam.transform.position += feet - cam.ViewportToWorldPoint(anchor);
        }

        private void OnEnable() { if (_panel) _panel.SetActive(true); }
        private void OnDisable()
        {
            if (_panel) _panel.SetActive(false);
            if (_camera) _camera.fieldOfView = _originalFov;
        }
        private void OnDestroy()
        {
            if (_panel) Destroy(_panel);
            if (_material) Destroy(_material);
        }
    }
}
