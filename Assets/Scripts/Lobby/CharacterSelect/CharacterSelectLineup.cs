using System.Collections.Generic;
using UnityEngine;

namespace LOP
{
    /// <summary>고를 수 있는 선수들을 로비 무대에 나란히 세운다. 카메라를 배경이 매 프레임 맞추므로(LobbyBackdrop) 그 뒤에 자리를 잡는다.</summary>
    [DefaultExecutionOrder(110)]
    public sealed class CharacterSelectLineup : MonoBehaviour
    {
        private static readonly Color OthersShade = new Color(0.62f, 0.62f, 0.7f, 1f);
        private const float GrowPerSecond = 1.6f;

        private readonly List<LobbyPlayer> _players = new List<LobbyPlayer>();
        private readonly List<float> _scales = new List<float>();
        private IReadOnlyList<ChibiBodyStyle> _styles;
        private Camera _camera;
        private LobbyBackdrop _backdrop;
        private GameObject _glow;
        private int _chosen = -1;

        public IReadOnlyList<LobbyPlayer> Players => _players;
        public GameObject Glow => _glow;

        public void Init(Camera cam, IReadOnlyList<ChibiBodyStyle> styles, CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog,
            LobbyBackdrop backdrop = null)
        {
            _camera = cam;
            _backdrop = backdrop;
            _styles = styles;
            foreach (var style in styles)
            {
                var player = new GameObject("Candidate" + style).AddComponent<LobbyPlayer>();
                player.transform.SetParent(transform, false);
                player.SmilesAtRest = true;
                player.Init(catalog, appearanceCatalog);
                _players.Add(player);
                _scales.Add(0f);
            }

            _glow = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _glow.name = "ChosenGlow";
            DestroyImmediate(_glow.GetComponent<Collider>());
            _glow.transform.SetParent(transform, false);
            var r = _glow.GetComponent<Renderer>();
            r.sharedMaterial = LobbyTunnel.MakeGlowMaterial("#FFE37A");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _glow.SetActive(false);
        }

        /// <summary>입은 옷·색은 내 것 그대로, 캐릭터만 저마다 다르게 입힌다.</summary>
        public void SetLook(System.Func<ChibiBodyStyle, PlayerLook> lookOf)
        {
            for (int i = 0; i < _players.Count; i++) _players[i].SetLook(lookOf(_styles[i]));
        }

        public void Choose(ChibiBodyStyle? style)
        {
            int before = _chosen;
            _chosen = -1;
            for (int i = 0; i < _styles.Count; i++)
                if (_styles[i] == style) _chosen = i;

            for (int i = 0; i < _players.Count; i++)
            {
                _players[i].SetShade(_chosen >= 0 && i != _chosen ? OthersShade : (Color?)null);
                if (i == _chosen && i != before) _players[i].React(ResultReaction.Happy, repeat: false);
                else if (i == before && i != _chosen) _players[i].React(ResultReaction.None);
            }
            _glow.SetActive(_chosen >= 0);
        }

        private void LateUpdate() => Place(Time.deltaTime);

        public void Place(float dt)
        {
            if (_camera == null) return;
            var feet = _camera.WorldToViewportPoint(LobbyPlayer.StandPosition);
            for (int i = 0; i < _players.Count; i++)
            {
                float target = CharacterSelectLayout.Scale(_players.Count, _camera.aspect, i == _chosen, _chosen >= 0);
                _scales[i] = _scales[i] == 0f ? target : Mathf.MoveTowards(_scales[i], target, GrowPerSecond * dt);
                float x = CharacterSelectLayout.CenterX(i, _players.Count, _camera.aspect);
                var at = _camera.ViewportToWorldPoint(new Vector3(x, feet.y, feet.z));
                _players[i].Stand(at, 180f, _scales[i]);
                if (_backdrop != null) _backdrop.SetStand(i, x, _scales[i]);
                if (i != _chosen) continue;
                _glow.transform.position = at;
                _glow.transform.localScale = new Vector3(0.85f, 0.004f, 0.85f) * _scales[i];
            }
        }

        private void OnDestroy()
        {
            if (_backdrop != null) _backdrop.ResetStands();
            if (_glow != null) LobbyTunnel.DestroyMaterials(_glow);
        }
    }
}
