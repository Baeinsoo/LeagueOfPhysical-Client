using System.Globalization;
using UnityEngine;

namespace LOP
{
    /// <summary>
    /// 룩(슬롯 코드→품목 코드)을 치비 몸에 반영한다 — 상·하의는 색을 덮고, 모자·장식은 원시도형(아트 없는
    /// 더미)을 붙이고, 얼굴은 표정을 고른다. 마스터데이터에 없는 코드·형식이 맞지 않는 값은 그 슬롯만
    /// 기본값으로 두고 나머지에 영향을 주지 않는다.
    /// </summary>
    public static class ChibiLookApplier
    {
        public const string HatSlotCode = "hat";
        /// <summary>모자 칸 품목의 종류 — 머리에 아무것도 쓰지 않는다.</summary>
        public const string BareHatKind = "bare";
        /// <summary>모자 칸 품목의 종류 — 몸에 든 고글. asset_key가 메시 이름의 뒷부분이다.</summary>
        public const string GogglesHatKind = "part";
        private const string AccessorySlotCode = "accessory";
        private const string TopSlotCode = "top";
        private const string BottomSlotCode = "bottom";
        private const string FaceSlotCode = "face";

        /// <summary>
        /// 옷 칸이 몸에 붙이는 부착물 이름의 앞머리. 연출(쓰러짐 등)이 이 이름으로 부착물을 찾아 떼어 낸다 —
        /// 새 칸을 더하면 이 앞머리로 이름을 짓는다.
        /// </summary>
        public const string AttachmentPrefix = "Look_";

        public const string HatChildName = AttachmentPrefix + "hat";

        public static bool IsAttachment(Transform t) => t != null && t.name.StartsWith(AttachmentPrefix, System.StringComparison.Ordinal);

        /// <summary>몸 프리팹이 머리 뼈 아래에 두는 정수리 자리(<see cref="ChibiHeadSpots"/>). 없으면 PolyOne 머리 관례(<see cref="ChibiHeadFrame"/>)로 얹는다.</summary>
        public const string HatAnchorName = ChibiHeadSpots.HatAnchorName;
        private const string AccessoryChildName = AttachmentPrefix + "accessory";
        private const float AccessoryForwardDistance = 0.08f;

        public readonly struct PrimitiveSpec
        {
            public readonly PrimitiveType Type;
            public readonly Color Color;
            public readonly float Size;

            public PrimitiveSpec(PrimitiveType type, Color color, float size)
            {
                Type = type;
                Color = color;
                Size = size;
            }
        }

        /// <summary>"#RRGGBB" 형식만 받는다 — 알파가 붙은 8자리·"#" 없는 값은 거부.</summary>
        public static bool TryParseHex(string hex, out Color color)
        {
            if (hex != null && hex.Length == 7 && hex[0] == '#' && ColorUtility.TryParseHtmlString(hex, out color))
            {
                return true;
            }
            color = Color.black;
            return false;
        }

        /// <summary>"cube:#RRGGBB:크기" / "sphere:#RRGGBB:크기" 형식. 모르는 도형·칸 수 불일치·숫자 아님은 거부.</summary>
        public static bool TryParsePrimitive(string key, out PrimitiveSpec spec)
        {
            spec = default;
            if (string.IsNullOrEmpty(key))
            {
                return false;
            }

            var parts = key.Split(':');
            if (parts.Length != 3)
            {
                return false;
            }

            PrimitiveType type;
            if (parts[0] == "cube") { type = PrimitiveType.Cube; }
            else if (parts[0] == "sphere") { type = PrimitiveType.Sphere; }
            else { return false; }

            if (!TryParseHex(parts[1], out var color))
            {
                return false;
            }
            if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
            {
                return false;
            }

            spec = new PrimitiveSpec(type, color, size);
            return true;
        }

        /// <summary>
        /// 그 사람의 색 — 상·하의는 입은 틴트 품목, 피부·머리는 캐릭터 외형 번호. 기본 품목·기본 번호면(고르지 않았으면)
        /// 그 캐릭터가 처음부터 가진 색(<see cref="ChibiBodyStyles.DefaultColors"/>)이다. 머리색은 쓰고 있는 머리 모양의 것.
        /// 사람마다 데이터로만 정해지므로 어느 화면·어느 판에서든 같은 사람은 같은 색이다.
        /// 룩이 없으면(사람이 아닌 몸·옛 서버) 전부 소년의 처음 색.
        /// </summary>
        public static ChibiColors ColorsFor(PlayerLook look, CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog)
        {
            var own = ChibiBodyStyles.DefaultColors(StyleFor(look));
            var chosen = look?.CharacterAppearance ?? default;
            return new ChibiColors(
                top: WornTint(look, catalog, TopSlotCode) ?? own.Top,
                skin: appearanceCatalog?.Chosen(AppearanceCatalog.SkinPart, chosen.SkinColorId) ?? own.Skin,
                hair: appearanceCatalog?.Chosen(AppearanceCatalog.HairPart, chosen.HairColorId) ?? ChibiBodyStyles.DefaultHairColor(PartsFor(look, catalog, appearanceCatalog).Hair) ?? own.Hair,
                bottom: WornTint(look, catalog, BottomSlotCode) ?? own.Bottom);
        }

        public static ChibiBodyStyle StyleFor(PlayerLook look) => ChibiBodyStyles.Resolve(look?.CharacterAppearance.BodyStyleId ?? 0);

        /// <summary>그 사람의 몸에서 켤 부위. 안 골랐거나 표에 없는 번호는 몸의 원래 것이다.</summary>
        public static ChibiParts PartsFor(PlayerLook look, CosmeticCatalog catalog, AppearanceCatalog appearanceCatalog)
        {
            var original = ChibiBodyStyles.OriginalParts(StyleFor(look));
            var chosen = look?.CharacterAppearance ?? default;
            return new ChibiParts(original.Body,
                appearanceCatalog?.AssetOf(AppearanceCatalog.FacePart, chosen.FaceStyleId) ?? original.Face,
                appearanceCatalog?.AssetOf(AppearanceCatalog.HairStylePart, chosen.HairStyleId) ?? original.Hair,
                GogglesFor(catalog?.ByCode(look?.SlotOrNull(HatSlotCode)), original.Goggles),
                HeadShapes.Of(appearanceCatalog?.AssetOf(AppearanceCatalog.HeadShapePart, chosen.HeadShapeId)));
        }

        /// <summary>모자 칸에 그 품목을 입었을 때 보이는 고글. 기본 품목·모르는 품목이면 몸의 원래 것이고, 다른 모자를 쓰면 벗는다.</summary>
        public static string GogglesFor(LOP.MasterData.Cosmetic hat, string original)
        {
            if (hat == null || hat.IsDefault) return original;
            return hat.AssetKind == GogglesHatKind ? hat.AssetKey : null;
        }

        //  골라 입은 틴트 품목의 색. 기본 품목은 "고르지 않음"이라 색이 없다.
        private static Color? WornTint(PlayerLook look, CosmeticCatalog catalog, string slotCode)
        {
            var worn = look != null && catalog != null ? catalog.ByCode(look.SlotOrNull(slotCode)) : null;
            return worn != null && !worn.IsDefault && worn.AssetKind == "tint" && TryParseHex(worn.AssetKey, out var color)
                ? color
                : (Color?)null;
        }

        /// <summary>룩의 얼굴 품목이 표정(expression)이고 코드가 <see cref="ChibiExpression"/> 이름이면 그 표정, 아니면 기본(Normal).</summary>
        public static ChibiExpression ExpressionFor(PlayerLook look, CosmeticCatalog catalog)
        {
            if (look != null && catalog != null)
            {
                var item = catalog.ByCode(look.SlotOrNull(FaceSlotCode));
                if (item != null && item.AssetKind == "expression"
                    && System.Enum.TryParse<ChibiExpression>(item.AssetKey, out var expression))
                {
                    return expression;
                }
            }
            return ChibiExpression.Normal;
        }

        /// <summary>모자(머리 뼈)·장식(가슴 뼈)을 룩대로 다시 붙인다. 이미 붙어 있으면 지우고 새로 붙인다(재입힘 안전).</summary>
        public static void ApplyPrimitives(GameObject visual, PlayerLook look, CosmeticCatalog catalog)
        {
            var head = FindHead(visual);
            var hatSpot = head != null ? head.Find(HatAnchorName) : null;
            ApplySlot(look, catalog, HatSlotCode, HatChildName, head, (go, spec) =>
            {
                if (hatSpot != null)
                {
                    //  몸마다 정수리 높이·머리 뼈 기울기가 다르다 — 프리팹이 둔 자리 위에 그 방향으로 얹는다.
                    go.transform.localPosition = hatSpot.localPosition + hatSpot.localRotation * Vector3.up * (spec.Size * 0.5f);
                    go.transform.localRotation = hatSpot.localRotation;
                    return;
                }
                //  머리 뼈 축은 PolyOne 관례(위 = −X)라 뼈 로컬 +Y를 위로 쓰면 뒤통수에 붙는다 — 얼굴 판과 같은 값을 쓴다.
                go.transform.localPosition = ChibiHeadFrame.Center + ChibiHeadFrame.Up * (ChibiHeadFrame.Radius + spec.Size * 0.5f);
                go.transform.localRotation = Quaternion.LookRotation(ChibiHeadFrame.Facing, ChibiHeadFrame.Up);
            });

            var chest = FindChest(visual);
            ApplySlot(look, catalog, AccessorySlotCode, AccessoryChildName, chest, (go, spec) =>
            {
                //  가슴 뼈의 축 관례는 문서화된 값이 없다 — 입히는 순간의 몸(visual) 앞·위를 뼈 로컬로 옮겨 쓴다.
                var forward = chest.InverseTransformDirection(visual.transform.forward);
                var up = chest.InverseTransformDirection(visual.transform.up);
                go.transform.localPosition = forward * AccessoryForwardDistance;
                go.transform.localRotation = Quaternion.LookRotation(forward, up);
            });
        }

        private static void ApplySlot(PlayerLook look, CosmeticCatalog catalog, string slotCode,
            string childName, Transform parent, System.Action<GameObject, PrimitiveSpec> place)
        {
            if (parent != null)
            {
                var existing = parent.Find(childName);
                if (existing != null)
                {
                    //  머티리얼은 입힐 때마다 새로 만든 것이라 오브젝트와 같이 지우지 않으면 쌓인다.
                    var oldRenderer = existing.GetComponent<MeshRenderer>();
                    if (oldRenderer != null && oldRenderer.sharedMaterial != null)
                    {
                        DestroySafely(oldRenderer.sharedMaterial);
                    }
                    //  플레이 중 Destroy는 프레임 끝까지 미뤄진다 — 같은 프레임에 다시 입히면 Find가 이 옛 것을
                    //  또 찾아 새로 만든 것이 남는다. 이름을 바꾸고 꺼서 다시는 찾히지 않게 한다.
                    existing.name = childName + "(removed)";
                    existing.gameObject.SetActive(false);
                    DestroySafely(existing.gameObject);
                }
            }

            if (look == null || catalog == null || parent == null)
            {
                return;
            }

            var item = catalog.ByCode(look.SlotOrNull(slotCode));
            if (item == null || item.AssetKind != "primitive" || !TryParsePrimitive(item.AssetKey, out var spec))
            {
                return;
            }

            var go = GameObject.CreatePrimitive(spec.Type);
            go.name = childName;

            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                //  플레이 중 Destroy는 프레임 끝까지 미뤄진다 — 그 사이 머리 뼈에 붙은 충돌체가 판정에 끼지 않게 먼저 끈다.
                collider.enabled = false;
                DestroySafely(collider);
            }

            go.transform.SetParent(parent, worldPositionStays: false);
            place(go, spec);
            go.transform.localScale = Vector3.one * spec.Size;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(renderer.sharedMaterial) { color = spec.Color };
        }

        /// <summary>
        /// 휴머노이드면 머리 뼈, 아니면(더미 리그 등) 이름이 "Head"인 자손으로 대신한다 — <see cref="ChibiFace"/>와
        /// 같은 방식.
        /// </summary>
        public static Transform FindHead(GameObject visual) => FindBone(visual, HumanBodyBones.Head, "Head");

        private static Transform FindChest(GameObject visual)
        {
            var bone = FindBone(visual, HumanBodyBones.Chest, null);
            if (bone != null)
            {
                return bone;
            }
            bone = FindBone(visual, HumanBodyBones.Spine, null);
            if (bone != null)
            {
                return bone;
            }
            return FindChildByName(visual.transform, "Chest") ?? FindChildByName(visual.transform, "Spine");
        }

        private static Transform FindBone(GameObject visual, HumanBodyBones bone, string fallbackName)
        {
            var animator = ChibiRig.AnimatorOf(visual);
            if (animator != null && animator.isHuman)
            {
                var transform = animator.GetBoneTransform(bone);
                if (transform != null)
                {
                    return transform;
                }
            }
            return fallbackName != null ? FindChildByName(visual.transform, fallbackName) : null;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            foreach (Transform child in root)
            {
                if (string.Equals(child.name, name, System.StringComparison.OrdinalIgnoreCase))
                {
                    return child;
                }
                var found = FindChildByName(child, name);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static void DestroySafely(Object obj)
        {
            if (UnityEngine.Application.isPlaying)
            {
                Object.Destroy(obj);
            }
            else
            {
                Object.DestroyImmediate(obj);
            }
        }
    }
}
