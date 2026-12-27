using UnityEngine;

namespace LOP
{
    // StageEffects가 정한 카메라 자세에서 선수의 발을 배경의 트랙/단상에 맞춘다.
    [DefaultExecutionOrder(100)]
    public sealed class LobbyBackdrop : MonoBehaviour
    {
        /// <summary>발밑 그림자를 그릴 수 있는 선수 수 — 셰이더의 _Stands 칸 수와 같다.</summary>
        public const int MaxStands = 6;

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
            _panel.transform.localPosition = Vector3.forward * 7f;
            _material = new Material(shader);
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
            _material.SetVector("_Foot", new Vector4(anchor.x, anchor.y, cam.aspect, scale));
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
