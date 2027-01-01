using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;

namespace LOP.UI
{
    /// <summary>라커룸 왼쪽 한 줄 — 옷 슬롯이면 입은 것, 외형 줄(캐릭터·눈코입·머리 모양·몸·색)이면 지금 고른 것의 이름.</summary>
    public readonly struct LockerRow
    {
        public readonly int SlotId;
        public readonly string SlotName;
        public readonly string EquippedName;
        /// <summary>외형 줄이면 true. 이때 <see cref="SlotId"/>는 <see cref="LockerViewModel"/>의 <c>~RowId</c> 가운데 하나다.</summary>
        public readonly bool IsAppearance;

        public LockerRow(int slotId, string slotName, string equippedName, bool isAppearance = false)
        {
            SlotId = slotId;
            SlotName = slotName;
            EquippedName = equippedName;
            IsAppearance = isAppearance;
        }
    }

    /// <summary>라커룸 오른쪽 그리드 한 칸 — 고른 슬롯에서 내가 가진 품목, 또는 외형 줄의 선택지 하나.</summary>
    public readonly struct LockerItem
    {
        /// <summary>옷이면 품목 번호, 외형 줄이면 그 선택지의 번호(색·부위·캐릭터).</summary>
        public readonly int CosmeticId;
        public readonly string Name;
        public readonly bool Equipped;
        public readonly bool IsDefault;
        /// <summary>외형 줄의 선택지면 그것을 나타내는 색 — 카드에 색 칩을 그린다.</summary>
        public readonly Color? Swatch;
        /// <summary>모양을 고르는 줄이면 카드에 쓸 그림 이름(<see cref="LockerPartArt"/>). 색 줄·옷은 null.</summary>
        public readonly string Picture;

        public LockerItem(int cosmeticId, string name, bool equipped, bool isDefault, Color? swatch = null, string picture = null)
        {
            CosmeticId = cosmeticId;
            Name = name;
            Equipped = equipped;
            IsDefault = isDefault;
            Swatch = swatch;
            Picture = picture;
        }
    }

    /// <summary>
    /// 라커룸 ViewModel. 맨 위 외형 줄은 캐릭터(소년·소녀 한 벌)와 눈코입·머리 모양·몸·색을 저마다 고르고, 옷 슬롯은 가진 것만 보여 주고 누르면 바로 입는다(사는 것은 상점).
    /// 입은 것·가진 것·외형은 전부 스토어(<see cref="EconomyStore"/>·<see cref="CharacterAppearanceStore"/>)에서 파생한다 — 자기 플래그를 따로 들지 않는다.
    /// </summary>
    public sealed class LockerViewModel : IDisposable
    {
        /// <summary>외형 줄의 자리 번호 — 카탈로그 슬롯 번호(양수)와 겹치지 않게 음수.</summary>
        public const int SkinRowId = -1;
        public const int HairRowId = -2;
        public const int CharacterRowId = -3;
        public const int HeadShapeRowId = -4;
        public const int FaceRowId = -5;
        public const int HairStyleRowId = -6;
        public const int BodyRowId = -7;

        /// <summary>캐릭터 한 벌이 아니라 섞어 고른 사람의 캐릭터 줄.</summary>
        public const string MixedName = "직접 고름";

        private readonly EconomyStore _store;
        private readonly CosmeticCatalog _catalog;
        internal LOP.MasterData.Cosmetic CosmeticById(int id) => _catalog.ById(id);
        private readonly IUserDataStore _users;
        private readonly CharacterAppearanceStore _appearance;
        private readonly AppearanceCatalog _appearanceCatalog;
        private readonly Func<string, SetLoadoutRequest, CancellationToken, UniTask<SetLoadoutResponse>> _setLoadout;
        private readonly Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> _setAppearance;
        private readonly CancellationTokenSource _cts = new();
        private readonly CompositeDisposable _subscriptions = new();

        private readonly ReactiveProperty<IReadOnlyList<LockerRow>> _rows = new(Array.Empty<LockerRow>());
        private readonly ReactiveProperty<int> _selectedSlotId = new(0);
        private readonly ReactiveProperty<IReadOnlyList<LockerItem>> _owned = new(Array.Empty<LockerItem>());
        private readonly ReactiveProperty<string> _message = new(string.Empty);

        public ReadOnlyReactiveProperty<IReadOnlyList<LockerRow>> Rows => _rows;
        public ReadOnlyReactiveProperty<int> SelectedSlotId => _selectedSlotId;
        public ReadOnlyReactiveProperty<IReadOnlyList<LockerItem>> Owned => _owned;
        public ReadOnlyReactiveProperty<string> Message => _message;

        /// <summary>고른 칸의 목록을 아는가. 옷은 조회가 끝나야 안다 — 그 전의 빈 목록은 "없음"이 아니라 "모름"이다.</summary>
        public bool ItemsKnown => _catalog.SlotById(_selectedSlotId.Value) == null || _store.Progress.CurrentValue != null;

        /// <summary>저장 요청이 응답을 기다리는 동안 true. 그동안 다른 요청은 무시한다. 닫았다 다시 열어도 이어진다.</summary>
        public ReadOnlyReactiveProperty<bool> Busy => _appearance.SavingLook;

        [VContainer.Inject]
        public LockerViewModel(EconomyStore store, CosmeticCatalog catalog, IUserDataStore users,
            CharacterAppearanceStore appearance, AppearanceCatalog appearanceCatalog)
            : this(store, catalog, users, appearance, appearanceCatalog, null, null)
        {
        }

        /// <param name="setLoadout">(userId, 요청, ct) → 로드아웃 설정. 시험이 가짜를 꽂는다. 기본은 WebAPI.SetLoadout.</param>
        /// <param name="setAppearance">(userId, 요청, ct) → 외형 저장. 시험이 가짜를 꽂는다. 기본은 WebAPI.SetCharacterAppearance.</param>
        public LockerViewModel(EconomyStore store, CosmeticCatalog catalog, IUserDataStore users,
            CharacterAppearanceStore appearance, AppearanceCatalog appearanceCatalog,
            Func<string, SetLoadoutRequest, CancellationToken, UniTask<SetLoadoutResponse>> setLoadout,
            Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> setAppearance)
        {
            _store = store;
            _catalog = catalog;
            _users = users;
            _appearance = appearance;
            _appearanceCatalog = appearanceCatalog;
            _setLoadout = setLoadout ?? WebAPI.SetLoadout;
            _setAppearance = setAppearance ?? WebAPI.SetCharacterAppearance;

            if (catalog.Slots.Count > 0) _selectedSlotId.Value = catalog.Slots[0].Id;

            //  상점에서 사고 돌아오거나 장착 응답이 오면 스토어가 바뀐다 — 그때마다 다시 파생한다.
            _subscriptions.Add(_store.Loadout.Subscribe(_ => Rebuild()));
            _subscriptions.Add(_store.Owned.Subscribe(_ => Rebuild()));
            _subscriptions.Add(_store.Progress.Subscribe(_ => Rebuild()));
            _subscriptions.Add(_appearance.Current.Subscribe(_ => Rebuild()));

            _store.RefreshAsync(_cts.Token).Forget();
            _appearance.RefreshAsync(_cts.Token).Forget();
        }

        /// <summary>그리드 칸을 눌렀다 — 외형 줄이면 그 캐릭터·색을 고르고, 옷 슬롯이면 그 품목을 입는다.</summary>
        public UniTask SelectItemAsync(int id) => _selectedSlotId.Value switch
        {
            CharacterRowId => ChooseCharacterAsync(ChibiBodyStyles.Resolve(id)),
            BodyRowId => ChooseBodyAsync(ChibiBodyStyles.Resolve(id)),
            HeadShapeRowId => ChoosePartAsync(AppearanceCatalog.HeadShapePart, id),
            FaceRowId => ChoosePartAsync(AppearanceCatalog.FacePart, id),
            HairStyleRowId => ChoosePartAsync(AppearanceCatalog.HairStylePart, id),
            SkinRowId => ChooseColorAsync(AppearanceCatalog.SkinPart, id),
            HairRowId => ChooseColorAsync(AppearanceCatalog.HairPart, id),
            _ => EquipAsync(id),
        };

        //  한 벌을 고른다 — 얼굴·머리 모양·고글까지 그 캐릭터의 원래 모습. 산 모자는 벗기지 않는다.
        private async UniTask ChooseCharacterAsync(ChibiBodyStyle style)
        {
            if (_appearance.SavingLook.Value || !AppearanceKnown || !KnowsWornHat()) return;
            bool sameParts = CurrentCharacter == style && !HidesUnknownPart;
            bool sameHat = !PicksOwnGoggles(WornHat);
            if (sameParts && sameHat) return;

            _appearance.SavingLook.Value = true;
            try
            {
                var stored = _appearance.Current.CurrentValue;
                if (!sameParts && !await SetAppearanceAsync(new CharacterAppearance(stored.SkinColorId, stored.HairColorId, (int)style))) return;
                if (!sameHat) await SetSlotAsync(HatSlot.Id, _catalog.DefaultOf(HatSlot.Id).Id);
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        //  몸만 바꾼다. "몸의 원래 것"으로 둔 얼굴·머리 모양·고글은 몸을 따라 바뀌므로, 지금 보이는 것을 고른 것으로 만들어 둔다.
        private async UniTask ChooseBodyAsync(ChibiBodyStyle style)
        {
            if (_appearance.SavingLook.Value || !AppearanceKnown || CurrentStyle == style || !KnowsWornHat()) return;

            _appearance.SavingLook.Value = true;
            try
            {
                if (!await KeepGogglesAsync(style)) return;
                var stored = _appearance.Current.CurrentValue;
                var shown = ShownParts;
                await SetAppearanceAsync(new CharacterAppearance(stored.SkinColorId, stored.HairColorId, (int)style, stored.HeadShapeId,
                    stored.FaceStyleId != 0 ? stored.FaceStyleId : _appearanceCatalog.IdOfAsset(AppearanceCatalog.FacePart, shown.Face),
                    stored.HairStyleId != 0 ? stored.HairStyleId : _appearanceCatalog.IdOfAsset(AppearanceCatalog.HairStylePart, shown.Hair)));
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        //  입은 것을 아직 못 받았으면 고글을 지킬 수도 벗길 수도 없다 — 바꾸지 않고, 다시 받아 온다.
        private bool KnowsWornHat()
        {
            //  부위 칸이 없는 옛 백엔드에는 고글 품목도 없어 지킬 것이 없다.
            if (_store.Progress.CurrentValue != null || !_appearance.KnowsParts) return true;
            _message.Value = EconomyMessages.For(0);
            RefreshStore();
            return false;
        }

        private async UniTask<bool> KeepGogglesAsync(ChibiBodyStyle next)
        {
            var hat = WornHat;
            string shown = ChibiBodyStyles.OriginalParts(CurrentStyle).Goggles;
            if (hat == null || !hat.IsDefault || shown == ChibiBodyStyles.OriginalParts(next).Goggles) return true;
            foreach (var item in _catalog.ItemsOfSlot(HatSlot.Id))
            {
                if (PicksOwnGoggles(item) && ChibiLookApplier.GogglesFor(item, null) == shown) return await SetSlotAsync(HatSlot.Id, item.Id);
            }
            return true;
        }

        private async UniTask ChoosePartAsync(string kind, int id)
        {
            if (_appearance.SavingLook.Value || !AppearanceKnown || (ShownPartId(kind) == id && !IsUnknownPart(kind, StoredPartId(kind)))) return;

            _appearance.SavingLook.Value = true;
            try
            {
                var stored = _appearance.Current.CurrentValue;
                await SetAppearanceAsync(new CharacterAppearance(stored.SkinColorId, stored.HairColorId, stored.BodyStyleId,
                    kind == AppearanceCatalog.HeadShapePart ? id : stored.HeadShapeId,
                    kind == AppearanceCatalog.FacePart ? id : stored.FaceStyleId,
                    kind == AppearanceCatalog.HairStylePart ? id : stored.HairStyleId));
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        public async UniTask ChooseColorAsync(string part, int colorId)
        {
            if (_appearance.SavingLook.Value || !AppearanceKnown) return;
            var (shownSkin, shownHair) = CurrentAppearanceIds();
            if ((part == AppearanceCatalog.SkinPart ? shownSkin : shownHair) == colorId) return;

            _appearance.SavingLook.Value = true;
            try
            {
                //  안 바꾼 부위는 받은 값 그대로 보낸다 — 이 클라 색표에 없는 색(새 마스터데이터)이어도 지우지 않게.
                var stored = _appearance.Current.CurrentValue;
                await SetAppearanceAsync(new CharacterAppearance(
                    part == AppearanceCatalog.SkinPart ? colorId : stored.SkinColorId,
                    part == AppearanceCatalog.HairPart ? colorId : stored.HairColorId,
                    stored.BodyStyleId, stored.HeadShapeId, stored.FaceStyleId, stored.HairStyleId));
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        public void SelectSlot(int slotId)
        {
            _selectedSlotId.Value = slotId;
            _message.Value = string.Empty;
            Rebuild();
        }

        public async UniTask EquipAsync(int cosmeticId)
        {
            if (_appearance.SavingLook.Value) return;

            var item = _catalog.ById(cosmeticId);
            if (item == null || EquippedIdOf(item.SlotId) == cosmeticId) return;

            _appearance.SavingLook.Value = true;
            try
            {
                await SetSlotAsync(item.SlotId, cosmeticId);
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        /// <summary>기본이 아닌 슬롯마다 기본 품목으로 차례로 갈아입고, 색·얼굴·머리 모양은 고른 몸의 원래 것으로 되돌린다. 하나라도 실패하면 거기서 멈춘다 —
        /// 이미 바뀐 슬롯은 서버 응답대로 둔다.</summary>
        public async UniTask ResetAllAsync()
        {
            if (_appearance.SavingLook.Value) return;

            _appearance.SavingLook.Value = true;
            try
            {
                if (AppearanceKnown)
                {
                    int defaultSkin = _appearanceCatalog.DefaultId(AppearanceCatalog.SkinPart);
                    int defaultHair = _appearanceCatalog.DefaultId(AppearanceCatalog.HairPart);
                    //  받은 값 그대로 비교한다 — 모르는 색이 기본색으로 보여도 서버엔 그 색이 남아 있다.
                    var stored = _appearance.Current.CurrentValue;
                    var original = new CharacterAppearance(defaultSkin, defaultHair, stored.BodyStyleId);
                    if (!stored.Equals(original) && !await SetAppearanceAsync(original)) return;
                }

                foreach (var slot in _catalog.Slots)
                {
                    var defaultItem = _catalog.DefaultOf(slot.Id);
                    if (defaultItem == null || EquippedIdOf(slot.Id) == defaultItem.Id) continue;

                    if (!await SetSlotAsync(slot.Id, defaultItem.Id)) return;
                }
            }
            finally
            {
                _appearance.SavingLook.Value = false;
            }
        }

        //  가진 인스턴스로 그 슬롯을 갈아입힌다. 성공하면 true. 가진 인스턴스가 없으면(예: 기본 품목이
        //  아직 지급 안 됨) 요청하지 않고 건너뛴 것으로 본다.
        private async UniTask<bool> SetSlotAsync(int slotId, int cosmeticId)
        {
            string userId = _users.user?.id;
            if (string.IsNullOrEmpty(userId)) return false;

            string userCosmeticId = FindOwnedInstanceId(cosmeticId);
            if (userCosmeticId == null) return true;

            var request = new SetLoadoutRequest { slotId = slotId, userCosmeticId = userCosmeticId };

            //  화면을 닫아도 요청은 끝까지 기다린다 — 서버는 이미 바꿨을 수 있고, 스토어는 로비까지 살아 있어
            //  로비 칩·캐릭터가 서버와 같아야 한다. 닫힌 뒤엔 이 VM의 값만 건드리지 않는다.
            SetLoadoutResponse response;
            try
            {
                response = await _setLoadout(userId, request, CancellationToken.None);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LockerViewModel] Failed to set loadout. error: {e.Message}");
                if (_disposed) return false;
                _message.Value = EconomyMessages.For(0);
                //  서버는 바꿨는데 응답만 잃었을 수 있다 — 진실은 다시 물어봐야 안다.
                RefreshStore();
                return false;
            }

            if (response != null && response.code == ResponseCode.SUCCESS)
            {
                _store.ApplyLoadout(response);
                if (!_disposed) _message.Value = string.Empty;
                return true;   // 닫혔어도 성공은 성공 — 이어서 보낼 요청이 남아 있으면 마저 보낸다
            }

            if (_disposed) return false;
            _message.Value = EconomyMessages.For(response?.code ?? 0);
            RefreshStore();
            return false;
        }

        private void RefreshStore() => _store.RefreshAsync(_cts.Token).Forget();

        private async UniTask<bool> SetAppearanceAsync(CharacterAppearance next)
        {
            string userId = _users.user?.id;
            if (string.IsNullOrEmpty(userId)) return false;

            var request = SetCharacterAppearanceRequest.From(next, _appearance.KnowsParts);
            //  옷과 같은 이유로 화면을 닫아도 끝까지 기다린다 — 로비 치비가 서버와 같아야 한다.
            CharacterAppearanceResponse response;
            try
            {
                response = await _setAppearance(userId, request, CancellationToken.None);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LockerViewModel] Failed to set appearance. error: {e.Message}");
                if (_disposed) return false;
                _message.Value = EconomyMessages.For(0);
                _appearance.RefreshAsync(_cts.Token).Forget();
                return false;
            }

            if (response != null && response.code == ResponseCode.SUCCESS)
            {
                _appearance.Apply(response);
                if (!_disposed) _message.Value = string.Empty;
                return true;
            }

            if (_disposed) return false;
            _message.Value = EconomyMessages.For(response?.code ?? 0);
            _appearance.RefreshAsync(_cts.Token).Forget();
            return false;
        }

        //  아직 못 받았으면(0,0) 모른다 — 지금 색을 지어내지 않는다. 받은 값은 백엔드가 늘 채워 준다.
        private bool AppearanceKnown => _appearance.Current.CurrentValue != default;

        private ChibiBodyStyle CurrentStyle => ChibiBodyStyles.Resolve(_appearance.Current.CurrentValue.BodyStyleId);

        //  외형만 본 지금 부위 — 모자 칸은 아직 모를 수 있어 여기 섞지 않는다(고글은 몸의 원래 것).
        private ChibiParts ShownParts => ChibiLookApplier.PartsFor(new PlayerLook(null, null, 0, _appearance.Current.CurrentValue), _catalog, _appearanceCatalog);

        /// <summary>지금 모습이 그대로 한 벌인 캐릭터. 섞어 골랐으면 null.</summary>
        private ChibiBodyStyle? CurrentCharacter
        {
            get
            {
                var original = ChibiBodyStyles.OriginalParts(CurrentStyle);
                var shapes = _appearanceCatalog.Parts(AppearanceCatalog.HeadShapePart);
                bool ownShape = shapes.Count == 0 || ShownPartId(AppearanceCatalog.HeadShapePart) == shapes[0].Id;
                return ownShape && ShownParts.Equals(original) ? CurrentStyle : (ChibiBodyStyle?)null;
            }
        }

        //  이 앱의 표에 없는 번호는 화면엔 몸의 원래 것으로 보이지만, 저장된 값은 그대로라 새 앱을 쓰는 남에게는 그것으로 보인다.
        private bool HidesUnknownPart =>
            IsUnknownPart(AppearanceCatalog.HeadShapePart, StoredPartId(AppearanceCatalog.HeadShapePart)) ||
            IsUnknownPart(AppearanceCatalog.FacePart, StoredPartId(AppearanceCatalog.FacePart)) ||
            IsUnknownPart(AppearanceCatalog.HairStylePart, StoredPartId(AppearanceCatalog.HairStylePart));

        private bool IsUnknownPart(string kind, int id) => id != 0 && _appearanceCatalog.AssetOf(kind, id) == null;

        private int StoredPartId(string kind)
        {
            var stored = _appearance.Current.CurrentValue;
            return kind == AppearanceCatalog.FacePart ? stored.FaceStyleId
                : kind == AppearanceCatalog.HairStylePart ? stored.HairStyleId : stored.HeadShapeId;
        }

        private LOP.MasterData.CosmeticSlot HatSlot => _catalog.SlotByCode(ChibiLookApplier.HatSlotCode);

        private LOP.MasterData.Cosmetic WornHat => HatSlot == null ? null : _catalog.ById(EquippedIdOf(HatSlot.Id));

        //  "쓰지 않음"과 고글 — 몸의 원래 고글을 직접 정하는 품목. 산 모자는 아니다.
        private static bool PicksOwnGoggles(LOP.MasterData.Cosmetic hat) =>
            hat != null && (hat.AssetKind == ChibiLookApplier.BareHatKind || hat.AssetKind == ChibiLookApplier.GogglesHatKind);

        private static string PictureOf(string kind, string asset) => kind switch
        {
            AppearanceCatalog.FacePart => LockerPartArt.FileName(LockerPartArt.Face, asset),
            AppearanceCatalog.HairStylePart => LockerPartArt.FileName(LockerPartArt.Hair, asset),
            _ => null,
        };

        private int ShownPartId(string kind)
        {
            var stored = _appearance.Current.CurrentValue;
            switch (kind)
            {
                case AppearanceCatalog.FacePart: return _appearanceCatalog.IdOfAsset(kind, ShownParts.Face);
                case AppearanceCatalog.HairStylePart: return _appearanceCatalog.IdOfAsset(kind, ShownParts.Hair);
                default:
                    var shapes = _appearanceCatalog.Parts(kind);
                    return _appearanceCatalog.AssetOf(kind, stored.HeadShapeId) != null ? stored.HeadShapeId : shapes.Count > 0 ? shapes[0].Id : 0;
            }
        }

        private (int skin, int hair) CurrentAppearanceIds()
        {
            var current = _appearance.Current.CurrentValue;
            return (_appearanceCatalog.Resolve(AppearanceCatalog.SkinPart, current.SkinColorId),
                    _appearanceCatalog.Resolve(AppearanceCatalog.HairPart, current.HairColorId));
        }

        private string FindOwnedInstanceId(int cosmeticId)
        {
            foreach (var owned in _store.Owned.CurrentValue)
            {
                if (owned.cosmeticId == cosmeticId) return owned.id;
            }
            return null;
        }

        //  로드아웃에 그 슬롯 줄이 없으면 기본 품목을 입은 것으로 본다(캐릭터도 기본으로 그린다).
        //  단 아직 한 번도 못 받았으면(진행도 없음) 아무것도 입지 않은 것으로 둔다 — 지어내지 않는다.
        internal int EquippedIdOf(int slotId)
        {
            if (_store.Progress.CurrentValue == null) return 0;

            foreach (var slot in _store.Loadout.CurrentValue)
            {
                if (slot.slotId == slotId) return slot.cosmeticId;
            }
            return _catalog.DefaultOf(slotId)?.Id ?? 0;
        }

        private static readonly (int rowId, string name, string kind)[] PartRows =
        {
            (HeadShapeRowId, "얼굴형", AppearanceCatalog.HeadShapePart),
            (FaceRowId, "눈코입", AppearanceCatalog.FacePart),
            (HairStyleRowId, "머리 모양", AppearanceCatalog.HairStylePart),
        };

        private string PartName(string kind, int id)
        {
            foreach (var option in _appearanceCatalog.Parts(kind)) if (option.Id == id) return option.Name;
            return string.Empty;
        }

        private string ColorName(string part, int id) => id != 0 && id == _appearanceCatalog.DefaultId(part) ? "기본" : _appearanceCatalog.NameOf(id);

        private void Rebuild()
        {
            var rows = new List<LockerRow>(_catalog.Slots.Count + 7);
            var (skin, hair) = AppearanceKnown ? CurrentAppearanceIds() : (0, 0);
            void AddAppearance(int rowId, string rowName, string chosen) => rows.Add(new LockerRow(rowId, rowName, AppearanceKnown ? chosen : string.Empty, isAppearance: true));
            AddAppearance(CharacterRowId, "캐릭터", CurrentCharacter is ChibiBodyStyle whole ? ChibiBodyStyles.NameOf(whole) : MixedName);
            //  부위 칸이 없는 옛 백엔드면 고를 수 없으니 보이지 않는다.
            if (_appearance.KnowsParts)
            {
                foreach (var (rowId, rowName, kind) in PartRows)
                {
                    if (_appearanceCatalog.Parts(kind).Count > 1) AddAppearance(rowId, rowName, PartName(kind, ShownPartId(kind)));
                }
                AddAppearance(BodyRowId, "몸", ChibiBodyStyles.NameOf(CurrentStyle));
            }
            AddAppearance(SkinRowId, "피부색", ColorName(AppearanceCatalog.SkinPart, skin));
            AddAppearance(HairRowId, "머리색", ColorName(AppearanceCatalog.HairPart, hair));
            foreach (var slot in _catalog.Slots)
            {
                rows.Add(new LockerRow(slot.Id, slot.Name, _catalog.ById(EquippedIdOf(slot.Id))?.Name ?? string.Empty));
            }
            _rows.Value = rows;

            int slotId = _selectedSlotId.Value;
            if (slotId == CharacterRowId || slotId == BodyRowId)
            {
                var styles = new List<LockerItem>();
                var chosen = slotId == BodyRowId ? CurrentStyle : CurrentCharacter;
                foreach (var style in ChibiBodyStyles.All)
                {
                    var own = ChibiBodyStyles.DefaultColors(style);
                    styles.Add(new LockerItem((int)style, ChibiBodyStyles.NameOf(style), AppearanceKnown && style == chosen, isDefault: false,
                        slotId == BodyRowId ? own.Top : own.Hair,
                        LockerPartArt.FileName(slotId == BodyRowId ? LockerPartArt.Body : LockerPartArt.Character, ChibiBodyStyles.AssetNameOf(style))));
                }
                _owned.Value = styles;
                return;
            }
            foreach (var (rowId, _, kind) in PartRows)
            {
                if (slotId != rowId) continue;
                int shown = AppearanceKnown ? ShownPartId(kind) : 0;
                var parts = new List<LockerItem>();
                foreach (var option in _appearanceCatalog.Parts(kind))
                {
                    parts.Add(new LockerItem(option.Id, option.Name, option.Id == shown, isDefault: false,
                        ChibiBodyStyles.DefaultHairColor(option.AssetName) ?? ChibiBodyStyles.DefaultColors(CurrentStyle).Skin,
                        PictureOf(kind, option.AssetName)));
                }
                _owned.Value = parts;
                return;
            }
            if (slotId == SkinRowId || slotId == HairRowId)
            {
                string part = slotId == SkinRowId ? AppearanceCatalog.SkinPart : AppearanceCatalog.HairPart;
                int current = slotId == SkinRowId ? skin : hair;
                int defaultId = _appearanceCatalog.DefaultId(part);
                var colors = new List<LockerItem>();
                foreach (var option in _appearanceCatalog.Options(part))
                {
                    //  기본 색은 캐릭터가 처음부터 가진 색이라 색표의 색이 아니라 그 색을 보인다.
                    bool isDefault = option.Id == defaultId;
                    var own = ChibiLookApplier.ColorsFor(new PlayerLook(null, null, 0, new CharacterAppearance(0, 0, (int)CurrentStyle, 0, 0,
                        _appearance.Current.CurrentValue.HairStyleId)), _catalog, _appearanceCatalog);
                    var swatch = !isDefault ? option.Color : slotId == SkinRowId ? own.Skin : own.Hair;
                    colors.Add(new LockerItem(option.Id, ColorName(part, option.Id), option.Id == current, isDefault, swatch));
                }
                _owned.Value = colors;
                return;
            }

            int equippedId = EquippedIdOf(slotId);
            var ownedIds = new HashSet<int>();
            foreach (var owned in _store.Owned.CurrentValue) ownedIds.Add(owned.cosmeticId);

            var items = new List<LockerItem>();
            foreach (var item in _catalog.ItemsOfSlot(slotId))
            {
                if (!ownedIds.Contains(item.Id)) continue;
                items.Add(new LockerItem(item.Id, item.Name, item.Id == equippedId, item.IsDefault));
            }
            _owned.Value = items;
        }

        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _cts.Cancel();
            _cts.Dispose();

            _subscriptions.Dispose();
            _rows.Dispose();
            _selectedSlotId.Dispose();
            _owned.Dispose();
            _message.Dispose();
        }
    }
}
