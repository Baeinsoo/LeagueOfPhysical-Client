using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using LOP.MasterData;
using LOP.UI;
using NUnit.Framework;
using R3;

namespace LOP.Tests
{
    /// <summary>
    /// 라커룸 ViewModel — 슬롯마다 입은 것, 고른 슬롯의 가진 것만(기본 포함), 바로 장착, 전부 기본으로.
    /// 실제 배포 카탈로그(ShopViewModelTests와 같은 소스)를 쓰고 조회·로드아웃은 가짜를 꽂는다.
    /// </summary>
    public class LockerViewModelTests
    {
        private sealed class FakeUserDataStore : IUserDataStore
        {
            public User user { get; set; }
            public UserProfile userProfile { get; set; }
            public ReadOnlyReactiveProperty<UserLocation> userLocation => null;
            public IReadOnlyDictionary<int, UserRating> userRatingByQueueId => null;
            public void Clear() { }
        }

        private static readonly CosmeticCatalog Catalog =
            new CosmeticCatalog(TestEconomyTables.Cosmetics, TestEconomyTables.CosmeticSlots, TestEconomyTables.Currencies);

        private static CosmeticSlot Hat => Catalog.SlotByCode("hat");
        private static CosmeticSlot Top => Catalog.SlotByCode("top");
        private static Cosmetic HatNone => Catalog.DefaultOf(Hat.Id);
        private static Cosmetic Red => Catalog.ByCode("hat_cube_red");
        private static Cosmetic Blue => Catalog.ByCode("hat_cube_blue");
        private static Cosmetic TopDefault => Catalog.DefaultOf(Top.Id);

        private static Cosmetic TopOther
        {
            get
            {
                foreach (var item in Catalog.ItemsOfSlot(Top.Id))
                {
                    if (item.Id != TopDefault.Id) return item;
                }
                Assert.Fail("상의 슬롯에 기본이 아닌 품목이 없다");
                return null;
            }
        }

        private static OwnedCosmeticDto Own(string id, Cosmetic item) =>
            new OwnedCosmeticDto { id = id, cosmeticId = item.Id, source = "x", acquiredAt = "2026-10-16T00:00:00.000Z" };

        private static LoadoutSlotDto Wear(CosmeticSlot slot, string instanceId, Cosmetic item) =>
            new LoadoutSlotDto { slotId = slot.Id, userCosmeticId = instanceId, cosmeticId = item.Id };

        //  기본 둘 + 빨간 모자를 가졌다.
        private static OwnedCosmeticDto[] DefaultOwned() => new[]
        {
            Own("u-none", HatNone), Own("u-red", Red), Own("u-top", TopDefault),
        };

        //  입은 것: 모자 = 빨간 모자, 상의 = 기본.
        private static LoadoutSlotDto[] RedHatLoadout() => new[]
        {
            Wear(Hat, "u-red", Red), Wear(Top, "u-top", TopDefault),
        };

        private static (LockerViewModel vm, EconomyStore store) NewViewModel(
            LoadoutSlotDto[] loadout, OwnedCosmeticDto[] owned,
            Func<string, SetLoadoutRequest, CancellationToken, UniTask<SetLoadoutResponse>> setLoadout = null)
        {
            var users = new FakeUserDataStore { user = new User { id = "me" } };
            var store = new EconomyStore(users, Catalog, (userId, ct) => UniTask.FromResult(new GetEconomyResponse
            {
                code = ResponseCode.SUCCESS,
                wallets = new[] { new WalletDto { currencyId = Catalog.CoinCurrencyId, balance = 0 } },
                progress = new ProgressDto { level = 1 },
                loadout = loadout,
                owned = owned,
            }));
            store.RefreshAsync(CancellationToken.None).Forget();
            var appearance = new CharacterAppearanceStore(users, (userId, ct) => UniTask.FromResult(AppearanceOk(0, 0, 0)));
            var vm = new LockerViewModel(store, Catalog, users, appearance, Palette, setLoadout, null);
            return (vm, store);
        }

        private static readonly AppearanceCatalog Palette = new AppearanceCatalog(TestEconomyTables.AppearanceColors, TestEconomyTables.AppearanceParts);

        private static CharacterAppearanceResponse AppearanceOk(int skin, int hair, int body = 1, int? shape = 0, int? face = 0, int? hairStyle = 0) => new CharacterAppearanceResponse
        {
            code = ResponseCode.SUCCESS,
            characterAppearance = new CharacterAppearanceDto { skinColorId = skin, hairColorId = hair, bodyStyleId = body,
                headShapeId = shape, faceStyleId = face, hairStyleId = hairStyle },
        };

        //  외형 시험용 — 서버가 준 외형(skin, hair)으로 시작한다. (0, 0)은 아직 못 받은 상태.
        private static (LockerViewModel vm, CharacterAppearanceStore appearance) NewAppearanceViewModel(
            int skin, int hair,
            Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> setAppearance, int body = 1)
        {
            var users = new FakeUserDataStore { user = new User { id = "me" } };
            var store = new EconomyStore(users, Catalog, (userId, ct) => UniTask.FromResult(new GetEconomyResponse
            {
                code = ResponseCode.SUCCESS,
                wallets = new[] { new WalletDto { currencyId = Catalog.CoinCurrencyId, balance = 0 } },
                progress = new ProgressDto { level = 1 },
                loadout = RedHatLoadout(),
                owned = DefaultOwned(),
            }));
            store.RefreshAsync(CancellationToken.None).Forget();
            var appearance = new CharacterAppearanceStore(users, (userId, ct) => UniTask.FromResult(AppearanceOk(skin, hair, body)));
            appearance.RefreshAsync(CancellationToken.None).Forget();
            var vm = new LockerViewModel(store, Catalog, users, appearance, Palette, null, setAppearance);
            return (vm, appearance);
        }

        //  성공 응답: 받은 요청을 기록하고 그대로 저장된 것처럼 돌려준다.
        private static Func<string, SetCharacterAppearanceRequest, CancellationToken, UniTask<CharacterAppearanceResponse>> SaveAppearance(
            List<SetCharacterAppearanceRequest> seen) =>
            (userId, request, ct) =>
            {
                seen.Add(request);
                return UniTask.FromResult(AppearanceOk(request.skinColorId, request.hairColorId, request.bodyStyleId ?? 0,
                    request.headShapeId, request.faceStyleId, request.hairStyleId));
            };

        //  성공 응답: 받은 요청을 기록하고, 지금 로드아웃에서 그 슬롯만 바꿔 돌려준다(서버와 같은 모양).
        private static Func<string, SetLoadoutRequest, CancellationToken, UniTask<SetLoadoutResponse>> Succeed(
            List<SetLoadoutRequest> seen, Func<EconomyStore> store, OwnedCosmeticDto[] owned)
        {
            return (userId, request, ct) =>
            {
                seen.Add(request);
                var next = new List<LoadoutSlotDto>();
                foreach (var slot in store().Loadout.CurrentValue)
                {
                    if (slot.slotId != request.slotId) next.Add(slot);
                }
                foreach (var o in owned)
                {
                    if (o.id == request.userCosmeticId)
                    {
                        next.Add(new LoadoutSlotDto { slotId = request.slotId, userCosmeticId = o.id, cosmeticId = o.cosmeticId });
                    }
                }
                return UniTask.FromResult(new SetLoadoutResponse { code = ResponseCode.SUCCESS, loadout = next.ToArray() });
            };
        }

        private static LockerRow RowOf(LockerViewModel vm, int slotId)
        {
            foreach (var row in vm.Rows.CurrentValue)
            {
                if (row.SlotId == slotId) return row;
            }
            Assert.Fail($"slot {slotId} row not found");
            return default;
        }

        private static List<int> OwnedIds(LockerViewModel vm)
        {
            var ids = new List<int>();
            foreach (var item in vm.Owned.CurrentValue) ids.Add(item.CosmeticId);
            return ids;
        }

        [Test]
        public void 슬롯_줄은_입은_것_이름()
        {
            var (vm, _) = NewViewModel(RedHatLoadout(), DefaultOwned());

            Assert.AreEqual(Red.Name, RowOf(vm, Hat.Id).EquippedName);
            Assert.AreEqual(TopDefault.Name, RowOf(vm, Top.Id).EquippedName);
            Assert.AreEqual(Hat.Name, RowOf(vm, Hat.Id).SlotName);
        }

        [Test]
        public void 가진_것만_보인다_기본_포함()
        {
            var (vm, _) = NewViewModel(RedHatLoadout(), DefaultOwned());

            vm.SelectSlot(Hat.Id);

            CollectionAssert.AreEqual(new[] { HatNone.Id, Red.Id }, OwnedIds(vm), "카탈로그 순서, 안 가진 파란 모자는 없다");
            foreach (var item in vm.Owned.CurrentValue)
            {
                Assert.AreEqual(item.CosmeticId == Red.Id, item.Equipped);
                Assert.AreEqual(item.CosmeticId == HatNone.Id, item.IsDefault);
            }
        }

        [Test]
        public void 장착하면_로드아웃_요청과_반영()
        {
            var seen = new List<SetLoadoutRequest>();
            EconomyStore storeRef = null;
            var owned = DefaultOwned();
            var (vm, store) = NewViewModel(RedHatLoadout(), owned, Succeed(seen, () => storeRef, owned));
            storeRef = store;
            vm.SelectSlot(Hat.Id);

            vm.EquipAsync(HatNone.Id).Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(Hat.Id, seen[0].slotId);
            Assert.AreEqual("u-none", seen[0].userCosmeticId, "가진 인스턴스 id로 요청한다");
            Assert.AreEqual(HatNone.Name, RowOf(vm, Hat.Id).EquippedName);
            Assert.IsFalse(vm.Busy.CurrentValue);
        }

        [Test]
        public void 이미_입은_것은_요청하지_않는다()
        {
            int calls = 0;
            var (vm, _) = NewViewModel(RedHatLoadout(), DefaultOwned(), (u, r, c) =>
            {
                calls++;
                return UniTask.FromResult(new SetLoadoutResponse { code = ResponseCode.SUCCESS });
            });
            vm.SelectSlot(Hat.Id);

            vm.EquipAsync(Red.Id).Forget();

            Assert.AreEqual(0, calls);
        }

        [Test]
        public void 전부_기본으로는_기본_아닌_슬롯만()
        {
            var seen = new List<SetLoadoutRequest>();
            EconomyStore storeRef = null;
            var owned = DefaultOwned();
            var (vm, store) = NewViewModel(RedHatLoadout(), owned, Succeed(seen, () => storeRef, owned));
            storeRef = store;

            vm.ResetAllAsync().Forget();

            Assert.AreEqual(1, seen.Count, "상의는 이미 기본이라 모자만 요청한다");
            Assert.AreEqual(Hat.Id, seen[0].slotId);
            Assert.AreEqual("u-none", seen[0].userCosmeticId);
            Assert.AreEqual(HatNone.Name, RowOf(vm, Hat.Id).EquippedName);
        }

        [Test]
        public void 전부_기본으로_실패하면_멈춘다()
        {
            var seen = new List<SetLoadoutRequest>();
            var owned = new[] { Own("u-none", HatNone), Own("u-red", Red), Own("u-top", TopDefault), Own("u-top2", TopOther) };
            var loadout = new[] { Wear(Hat, "u-red", Red), Wear(Top, "u-top2", TopOther) };
            var (vm, _) = NewViewModel(loadout, owned, (u, r, c) =>
            {
                seen.Add(r);
                return UniTask.FromResult(new SetLoadoutResponse { code = ResponseCode.ACCOUNT_FROZEN });
            });

            vm.ResetAllAsync().Forget();

            Assert.AreEqual(1, seen.Count, "첫 거절에서 멈춘다");
            Assert.AreEqual(EconomyMessages.For(ResponseCode.ACCOUNT_FROZEN), vm.Message.CurrentValue);
            Assert.AreEqual(Red.Name, RowOf(vm, Hat.Id).EquippedName, "거절된 슬롯은 그대로");
            Assert.IsFalse(vm.Busy.CurrentValue);
        }

        [Test]
        public void 응답_기다리는_동안_두_번_요청_없음()
        {
            int calls = 0;
            var pending = new UniTaskCompletionSource<SetLoadoutResponse>();
            var (vm, _) = NewViewModel(RedHatLoadout(), DefaultOwned(), (u, r, c) =>
            {
                calls++;
                return pending.Task;
            });
            vm.SelectSlot(Hat.Id);

            vm.EquipAsync(HatNone.Id).Forget();
            vm.EquipAsync(HatNone.Id).Forget();
            vm.ResetAllAsync().Forget();

            Assert.AreEqual(1, calls);
            Assert.IsTrue(vm.Busy.CurrentValue);
            vm.Dispose();
        }

        [Test]
        public void 가진_것이_늘면_목록이_다시_만들어진다()
        {
            var (vm, store) = NewViewModel(RedHatLoadout(), DefaultOwned());
            vm.SelectSlot(Hat.Id);

            store.ApplyPurchase(new PurchaseCosmeticResponse { code = ResponseCode.SUCCESS, owned = Own("u-blue", Blue) });

            CollectionAssert.AreEquivalent(new[] { HatNone.Id, Red.Id, Blue.Id }, OwnedIds(vm));
        }

        [Test]
        public void 받기_전에는_입은_것을_지어내지_않는다()
        {
            var users = new FakeUserDataStore { user = new User { id = "me" } };
            var never = new UniTaskCompletionSource<GetEconomyResponse>();
            var store = new EconomyStore(users, Catalog, (userId, ct) => never.Task);
            var appearance = new CharacterAppearanceStore(users, (userId, ct) => new UniTaskCompletionSource<CharacterAppearanceResponse>().Task);
            var vm = new LockerViewModel(store, Catalog, users, appearance, Palette, null, null);

            Assert.IsNotEmpty(vm.Rows.CurrentValue, "슬롯 줄은 카탈로그가 정한다");
            foreach (var row in vm.Rows.CurrentValue)
            {
                Assert.AreEqual(string.Empty, row.EquippedName, "서버가 아직 안 알려 준 입은 것을 기본 품목으로 채우지 않는다");
            }
            vm.Dispose();
        }

        [Test]
        public void 응답_전에_화면을_닫아도_서버가_바꾼_장착은_스토어에_남는다()
        {
            var pending = new UniTaskCompletionSource<SetLoadoutResponse>();
            var (vm, store) = NewViewModel(RedHatLoadout(), DefaultOwned(), (u, r, c) => pending.Task);
            vm.SelectSlot(Hat.Id);
            vm.EquipAsync(HatNone.Id).Forget();

            vm.Dispose();
            pending.TrySetResult(new SetLoadoutResponse
            {
                code = ResponseCode.SUCCESS,
                loadout = new[] { Wear(Hat, "u-none", HatNone), Wear(Top, "u-top", TopDefault) },
            });

            int hatId = 0;
            foreach (var slot in store.Loadout.CurrentValue) if (slot.slotId == Hat.Id) hatId = slot.cosmeticId;
            Assert.AreEqual(HatNone.Id, hatId, "로비로 돌아가도 서버와 같은 장착이 보여야 한다");
        }

        [Test]
        public void 맨_위에_외형_줄이_있고_지금_고른_이름이다()
        {
            var (vm, _) = NewAppearanceViewModel(104, 0, SaveAppearance(new List<SetCharacterAppearanceRequest>()), body: 2);

            var rows = vm.Rows.CurrentValue;
            Assert.AreEqual(LockerViewModel.CharacterRowId, rows[0].SlotId);
            CollectionAssert.AreEqual(new[] { "캐릭터", "얼굴형", "눈코입", "머리 모양", "몸", "피부색", "머리색" },
                System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(rows, 7), x => x.SlotName));
            CollectionAssert.AreEqual(new[] { "소녀", "기본", "동그란 눈", "묶음 머리", "소녀", "구릿빛", "기본" },
                System.Linq.Enumerable.Select(System.Linq.Enumerable.Take(rows, 7), x => x.EquippedName));
            Assert.IsTrue(rows[0].IsAppearance);
            Assert.IsFalse(RowOf(vm, Hat.Id).IsAppearance);
        }

        [Test]
        public void 모양을_고르는_카드마다_서로_다른_실제_그림이_있다()
        {
            var (vm, _) = NewAppearanceViewModel(103, 202, SaveAppearance(new List<SetCharacterAppearanceRequest>()));
            var seen = new HashSet<UnityEngine.Texture2D>();

            foreach (int row in new[] { LockerViewModel.CharacterRowId, LockerViewModel.HeadShapeRowId, LockerViewModel.FaceRowId, LockerViewModel.HairStyleRowId, LockerViewModel.BodyRowId })
            {
                vm.SelectSlot(row);
                foreach (var item in vm.Owned.CurrentValue)
                {
                    var picture = LockerPartArt.Load(item.Picture);
                    Assert.IsNotNull(picture, $"{item.Name}({item.Picture}) 그림이 없다 — 메뉴 \"LOP/라커룸 외형 카드 그림 굽기\"를 돌린다");
                    Assert.IsTrue(seen.Add(picture), item.Picture);
                }
            }
            Assert.AreEqual(8 + HeadShapes.Names.Length, seen.Count);
        }

        [Test]
        public void 피부_줄을_고르면_색표_다섯_칸과_지금_색_표시()
        {
            var (vm, _) = NewAppearanceViewModel(103, 202, SaveAppearance(new List<SetCharacterAppearanceRequest>()));

            vm.SelectSlot(LockerViewModel.SkinRowId);

            var items = vm.Owned.CurrentValue;
            Assert.AreEqual(5, items.Count);
            Assert.AreEqual(101, items[0].CosmeticId);
            Assert.IsTrue(items[0].Swatch.HasValue);
            Assert.IsTrue(items[2].Equipped);
            Assert.IsFalse(items[0].Equipped);
        }

        [Test]
        public void 색을_고르면_다른_부위는_지금_값으로_한_번_저장하고_반영한다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, appearance) = NewAppearanceViewModel(103, 202, SaveAppearance(seen));
            vm.SelectSlot(LockerViewModel.HairRowId);

            vm.SelectItemAsync(204).Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual((103, 204), (seen[0].skinColorId, seen[0].hairColorId));
            Assert.AreEqual(new CharacterAppearance(103, 204, 1), appearance.Current.CurrentValue);
            Assert.AreEqual("금발", RowOf(vm, LockerViewModel.HairRowId).EquippedName);
        }

        //  백엔드는 고른 적 없는 사람에게도 기본값을 채워 준다 — 0은 "아직 못 받음"뿐이다. 그때 고르면
        //  다른 부위 값을 지어내 덮어쓰게 되므로 요청하지 않는다.
        [Test]
        public void 받기_전엔_색을_골라도_요청하지_않는다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(0, 0, SaveAppearance(seen), body: 0);
            vm.SelectSlot(LockerViewModel.HairRowId);

            vm.SelectItemAsync(202).Forget();

            Assert.AreEqual(0, seen.Count);
            Assert.AreEqual(string.Empty, RowOf(vm, LockerViewModel.HairRowId).EquippedName);
            Assert.AreEqual(string.Empty, RowOf(vm, LockerViewModel.CharacterRowId).EquippedName);
        }

        [Test]
        public void 캐릭터를_고르면_색은_그대로_두고_한_벌로_바꾼다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, appearance) = NewAppearanceViewModel(103, 202, SaveAppearance(seen));
            vm.SelectSlot(LockerViewModel.CharacterRowId);
            CollectionAssert.AreEqual(new[] { "소년", "소녀" }, System.Linq.Enumerable.Select(vm.Owned.CurrentValue, i => i.Name));
            Assert.IsTrue(vm.Owned.CurrentValue[0].Equipped);

            vm.SelectItemAsync((int)ChibiBodyStyle.Boy).Forget();
            Assert.AreEqual(0, seen.Count, "이미 고른 캐릭터");

            vm.SelectItemAsync((int)ChibiBodyStyle.Girl).Forget();
            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual((103, 202, 2), (seen[0].skinColorId, seen[0].hairColorId, seen[0].bodyStyleId ?? 0));
            Assert.AreEqual(new CharacterAppearance(103, 202, 2), appearance.Current.CurrentValue);
            Assert.IsTrue(vm.Owned.CurrentValue[1].Equipped);
        }

        //  기본 색은 캐릭터마다 다르다 — 색표의 갈색을 보여 주면 소년의 파란 머리와 어긋난다.
        [Test]
        public void 기본_색_칸은_고른_캐릭터의_처음_색을_보인다()
        {
            var (vm, _) = NewAppearanceViewModel(101, 201, SaveAppearance(new List<SetCharacterAppearanceRequest>()));

            vm.SelectSlot(LockerViewModel.HairRowId);

            Assert.AreEqual(ChibiBodyStyles.DefaultColors(ChibiBodyStyle.Boy).Hair, vm.Owned.CurrentValue[0].Swatch.Value);
            Assert.AreEqual("기본", vm.Owned.CurrentValue[0].Name);
        }

        //  캐릭터 칸을 모르는 옛 백엔드는 0으로 온다 — 0을 보내면 어느 백엔드든 400으로 거절한다.
        [Test]
        public void 캐릭터를_모르면_색만_바꿀_때_캐릭터_칸을_빼고_보낸다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(103, 202, SaveAppearance(seen), body: 0);
            vm.SelectSlot(LockerViewModel.HairRowId);

            vm.SelectItemAsync(204).Forget();
            StringAssert.DoesNotContain("bodyStyleId", GameFramework.Http.HttpJson.SerializeObject(seen[0]));

            vm.SelectSlot(LockerViewModel.CharacterRowId);
            vm.SelectItemAsync((int)ChibiBodyStyle.Girl).Forget();
            StringAssert.Contains("bodyStyleId", GameFramework.Http.HttpJson.SerializeObject(seen[1]));
        }

        [Test]
        public void 지금_색을_다시_누르면_요청하지_않는다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(103, 202, SaveAppearance(seen));
            vm.SelectSlot(LockerViewModel.SkinRowId);

            vm.SelectItemAsync(103).Forget();

            Assert.AreEqual(0, seen.Count);
        }

        [Test]
        public void 외형_응답을_기다리는_동안_두_번_요청_없음()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var pending = new UniTaskCompletionSource<CharacterAppearanceResponse>();
            var (vm, _) = NewAppearanceViewModel(103, 202, (userId, request, ct) => { seen.Add(request); return pending.Task; });
            vm.SelectSlot(LockerViewModel.SkinRowId);

            vm.SelectItemAsync(104).Forget();
            vm.SelectItemAsync(105).Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.IsTrue(vm.Busy.CurrentValue);
            pending.TrySetResult(AppearanceOk(104, 202));
            Assert.IsFalse(vm.Busy.CurrentValue);
        }

        [Test]
        public void 고를_수_없는_색이면_안내하고_그대로다()
        {
            var (vm, appearance) = NewAppearanceViewModel(103, 202,
                (userId, request, ct) => UniTask.FromResult(new CharacterAppearanceResponse { code = ResponseCode.INVALID_APPEARANCE_COLOR }));
            vm.SelectSlot(LockerViewModel.SkinRowId);

            vm.SelectItemAsync(104).Forget();

            Assert.AreEqual("고를 수 없는 외형이에요", vm.Message.CurrentValue);
            Assert.AreEqual(new CharacterAppearance(103, 202, 1), appearance.Current.CurrentValue);
        }

        [Test]
        public void 전부_기본으로는_외형도_기본값으로_한_번_저장한다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, appearance) = NewAppearanceViewModel(104, 203, SaveAppearance(seen), body: 2);

            vm.ResetAllAsync().Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual((101, 201), (seen[0].skinColorId, seen[0].hairColorId));
            Assert.AreEqual(new CharacterAppearance(101, 201, 2), appearance.Current.CurrentValue, "고른 캐릭터는 되돌리지 않는다");
        }

        [Test]
        public void 외형이_이미_기본이면_전부_기본으로가_외형을_요청하지_않는다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(101, 201, SaveAppearance(seen));

            vm.ResetAllAsync().Forget();

            Assert.AreEqual(0, seen.Count);
        }

        [Test]
        public void 옷_칸을_고르면_옷_장착으로_간다()
        {
            var seen = new List<SetLoadoutRequest>();
            EconomyStore store = null;
            var owned = DefaultOwned();
            var made = NewViewModel(RedHatLoadout(), owned, Succeed(seen, () => store, owned));
            store = made.store;
            made.vm.SelectSlot(Hat.Id);

            made.vm.SelectItemAsync(HatNone.Id).Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual(Hat.Id, seen[0].slotId);
        }

        //  서버엔 이 클라 색표에 없는 색(새 마스터데이터)이 저장돼 있을 수 있다 — 안 바꾼 부위는 받은 값 그대로 보낸다.
        [Test]
        public void 모르는_색이_저장돼_있어도_안_바꾼_부위는_그대로_보낸다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(106, 202, SaveAppearance(seen));
            vm.SelectSlot(LockerViewModel.HairRowId);

            vm.SelectItemAsync(204).Forget();

            Assert.AreEqual((106, 204), (seen[0].skinColorId, seen[0].hairColorId));
        }

        [Test]
        public void 모르는_색이_저장돼_있으면_전부_기본으로가_외형을_되돌린다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var (vm, _) = NewAppearanceViewModel(106, 201, SaveAppearance(seen));

            vm.ResetAllAsync().Forget();

            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual((101, 201), (seen[0].skinColorId, seen[0].hairColorId));
        }

        //  외형과 옷을 함께 바꾸는 시험용 — 둘 다 서버처럼 저장하고, 보낸 순서를 적는다.
        private sealed class Wardrobe
        {
            public readonly List<string> Sent = new List<string>();
            public LockerViewModel Vm { get; private set; }
            public readonly CharacterAppearanceStore Appearance;
            private readonly Func<LockerViewModel> open;
            public readonly EconomyStore Store;
            public bool RefuseLoadout, RefuseAppearance;
            /// <summary>서버는 저장했는데 응답만 잃어버린다.</summary>
            public bool LoseAppearanceResponse;
            /// <summary>서버에 저장돼 있는 외형 — 조회가 이것을 돌려준다.</summary>
            private CharacterAppearance onServer;
            private CharacterAppearanceResponse Saved() => AppearanceOk(onServer.SkinColorId, onServer.HairColorId, onServer.BodyStyleId,
                onServer.HeadShapeId, onServer.FaceStyleId, onServer.HairStyleId);
            /// <summary>있으면 첫 요청의 응답을 이것이 풀릴 때까지 붙든다.</summary>
            public UniTaskCompletionSource Hold;

            private async UniTask WaitAsync()
            {
                var hold = Hold;
                Hold = null;
                if (hold != null) await hold.Task;
            }

            public Wardrobe(CharacterAppearance start, string hat, bool economyKnown = true)
            {
                var users = new FakeUserDataStore { user = new User { id = "me" } };
                var owned = new List<OwnedCosmeticDto>();
                foreach (var item in Catalog.ItemsOfSlot(Hat.Id)) owned.Add(Own("u-" + item.Code, item));
                Store = new EconomyStore(users, Catalog, (userId, ct) => !economyKnown ? UniTask.FromResult<GetEconomyResponse>(null) : UniTask.FromResult(new GetEconomyResponse
                {
                    code = ResponseCode.SUCCESS,
                    wallets = new[] { new WalletDto { currencyId = Catalog.CoinCurrencyId, balance = 0 } },
                    progress = new ProgressDto { level = 1 },
                    loadout = new[] { Wear(Hat, "u-" + hat, Catalog.ByCode(hat)) },
                    owned = owned.ToArray(),
                }));
                Store.RefreshAsync(CancellationToken.None).Forget();
                onServer = start;
                Appearance = new CharacterAppearanceStore(users, (userId, ct) => UniTask.FromResult(Saved()));
                Appearance.RefreshAsync(CancellationToken.None).Forget();
                open = () => new LockerViewModel(Store, Catalog, users, Appearance, Palette, async (userId, request, ct) =>
                {
                    Sent.Add(request.userCosmeticId);
                    await WaitAsync();
                    if (RefuseLoadout) return new SetLoadoutResponse { code = ResponseCode.ACCOUNT_FROZEN };
                    return new SetLoadoutResponse
                    {
                        code = ResponseCode.SUCCESS,
                        loadout = new[] { Wear(Hat, request.userCosmeticId, Catalog.ByCode(request.userCosmeticId.Substring(2))) },
                    };
                }, async (userId, r, ct) =>
                {
                    Sent.Add($"{r.bodyStyleId}/{r.headShapeId}/{r.faceStyleId}/{r.hairStyleId}");
                    await WaitAsync();
                    if (RefuseAppearance) return new CharacterAppearanceResponse { code = ResponseCode.ACCOUNT_FROZEN };
                    onServer = new CharacterAppearance(r.skinColorId, r.hairColorId, r.bodyStyleId ?? 0, r.headShapeId ?? 0, r.faceStyleId ?? 0, r.hairStyleId ?? 0);
                    if (LoseAppearanceResponse) { LoseAppearanceResponse = false; throw new Exception("응답 유실"); }
                    return Saved();
                });
                Vm = open();
            }

            /// <summary>화면을 닫았다 다시 연다 — 스토어는 그대로, ViewModel만 새로.</summary>
            public void Reopen()
            {
                Vm.Dispose();
                Vm = open();
            }

            public void Pick(int rowId, int id)
            {
                Vm.SelectSlot(rowId);
                Vm.SelectItemAsync(id).Forget();
            }

            public ChibiParts Shown => ChibiLookApplier.PartsFor(
                LobbyLook.From(Store.Loadout.CurrentValue, Appearance.Current.CurrentValue, Catalog, "", 1), Catalog, Palette);
        }

        private static CharacterAppearance Look(int body, int face = 0, int hairStyle = 0) => new CharacterAppearance(103, 202, body, 0, face, hairStyle);

        [Test]
        public void 부위_하나를_고르면_나머지는_받은_값_그대로_보낸다()
        {
            var w = new Wardrobe(Look(1), "hat_none");

            w.Pick(LockerViewModel.FaceRowId, 402);
            w.Pick(LockerViewModel.HairStyleRowId, 502);
            w.Pick(LockerViewModel.HairStyleRowId, 502);

            CollectionAssert.AreEqual(new[] { "1/0/402/0", "1/0/402/502" }, w.Sent, "이미 고른 것을 다시 누르면 보내지 않는다");
            Assert.AreEqual(new ChibiParts("Boy", "Girl", "Girl", "Boy"), w.Shown);
            Assert.AreEqual(LockerViewModel.MixedName, RowOf(w.Vm, LockerViewModel.CharacterRowId).EquippedName);
            Assert.AreEqual("소년", RowOf(w.Vm, LockerViewModel.BodyRowId).EquippedName);
        }

        [Test]
        public void 얼굴형을_고르면_섞은_모습이_되고_기본으로_되돌릴_수_있다()
        {
            var w = new Wardrobe(Look(1), "hat_none");
            Assert.AreEqual("소년", RowOf(w.Vm, LockerViewModel.CharacterRowId).EquippedName);

            w.Pick(LockerViewModel.HeadShapeRowId, 302);
            Assert.AreEqual("찹쌀떡", RowOf(w.Vm, LockerViewModel.HeadShapeRowId).EquippedName);
            Assert.AreEqual(LockerViewModel.MixedName, RowOf(w.Vm, LockerViewModel.CharacterRowId).EquippedName);
            Assert.AreEqual(HeadShapes.Of("Mochi"), w.Shown.Shape);

            w.Pick(LockerViewModel.HeadShapeRowId, 301);
            CollectionAssert.AreEqual(new[] { "1/302/0/0", "1/301/0/0" }, w.Sent);
            Assert.AreEqual("소년", RowOf(w.Vm, LockerViewModel.CharacterRowId).EquippedName);
        }

        [Test]
        public void 색을_바꿔도_고른_부위가_남는다()
        {
            var w = new Wardrobe(Look(1, 402, 502), "hat_none");
            w.Pick(LockerViewModel.SkinRowId, 104);
            CollectionAssert.AreEqual(new[] { "1/0/402/502" }, w.Sent);
        }

        //  안 고른 부위는 "몸의 원래 것"이라, 그대로 두면 몸을 바꿀 때 얼굴·머리·고글까지 따라 바뀐다.
        [TestCase(1, 2, "hat_none", "u-hat_goggles", "2/0/401/501")]
        [TestCase(2, 1, "hat_none", "u-hat_bare", "1/0/402/502")]
        [TestCase(1, 2, "hat_bare", null, "2/0/401/501")]
        [TestCase(1, 2, "hat_cube_red", null, "2/0/401/501")]
        public void 몸만_바꾸면_얼굴과_머리와_고글은_보이던_그대로다(int from, int to, string hat, string hatSent, string appearanceSent)
        {
            var w = new Wardrobe(Look(from), hat);
            var before = w.Shown;

            w.Pick(LockerViewModel.BodyRowId, to);

            CollectionAssert.AreEqual(hatSent == null ? new[] { appearanceSent } : new[] { hatSent, appearanceSent }, w.Sent);
            Assert.AreEqual(new ChibiParts(to == 1 ? "Boy" : "Girl", before.Face, before.Hair, before.Goggles), w.Shown);
        }

        [Test]
        public void 고글을_못_지키면_몸도_바꾸지_않는다()
        {
            var w = new Wardrobe(Look(1), "hat_none") { RefuseLoadout = true };
            w.Pick(LockerViewModel.BodyRowId, 2);
            CollectionAssert.AreEqual(new[] { "u-hat_goggles" }, w.Sent);
            Assert.AreEqual(Look(1), w.Appearance.Current.CurrentValue);
            Assert.IsFalse(w.Vm.Busy.CurrentValue);
        }

        [Test]
        public void 응답_전에_화면을_닫아도_몸_바꾸기는_끝까지_저장된다()
        {
            var hold = new UniTaskCompletionSource();
            var w = new Wardrobe(Look(1), "hat_none") { Hold = hold };
            w.Pick(LockerViewModel.BodyRowId, 2);

            w.Vm.Dispose();
            hold.TrySetResult();

            CollectionAssert.AreEqual(new[] { "u-hat_goggles", "2/0/401/501" }, w.Sent);
            Assert.AreEqual(Look(2, 401, 501), w.Appearance.Current.CurrentValue);
        }

        [Test]
        public void 응답_전에_화면을_닫아도_캐릭터를_고르면_고글까지_풀린다()
        {
            var hold = new UniTaskCompletionSource();
            var w = new Wardrobe(Look(1), "hat_goggles") { Hold = hold };
            w.Pick(LockerViewModel.CharacterRowId, 2);

            w.Vm.Dispose();
            hold.TrySetResult();

            CollectionAssert.AreEqual(new[] { "2/0/0/0", "u-hat_none" }, w.Sent);
            Assert.AreEqual(new ChibiParts("Girl", "Girl", "Girl", null), w.Shown);
        }

        [Test]
        public void 저장_중에_닫았다_다시_열면_끝날_때까지_기다렸다_고른다()
        {
            var hold = new UniTaskCompletionSource();
            var w = new Wardrobe(Look(1), "hat_none") { Hold = hold };
            w.Pick(LockerViewModel.FaceRowId, 402);

            w.Reopen();
            Assert.IsTrue(w.Vm.Busy.CurrentValue, "앞 화면의 저장이 안 끝났다");
            w.Pick(LockerViewModel.HairStyleRowId, 502);
            CollectionAssert.AreEqual(new[] { "1/0/402/0" }, w.Sent, "옛 값을 실어 보내면 앞 선택이 지워진다");

            hold.TrySetResult();
            Assert.IsFalse(w.Vm.Busy.CurrentValue);
            w.Pick(LockerViewModel.HairStyleRowId, 502);
            CollectionAssert.AreEqual(new[] { "1/0/402/0", "1/0/402/502" }, w.Sent);
            Assert.AreEqual(Look(1, 402, 502), w.Appearance.Current.CurrentValue);
        }

        [Test]
        public void 앞_화면의_저장이_실패해도_다시_연_화면은_풀린다()
        {
            var hold = new UniTaskCompletionSource();
            var w = new Wardrobe(Look(1), "hat_none") { Hold = hold, RefuseAppearance = true };
            w.Pick(LockerViewModel.FaceRowId, 402);
            w.Reopen();

            hold.TrySetException(new Exception("망 끊김"));

            Assert.IsFalse(w.Vm.Busy.CurrentValue);
        }

        [Test]
        public void 저장은_됐는데_응답을_잃고_화면까지_다시_열어도_앞_선택이_남는다()
        {
            var hold = new UniTaskCompletionSource();
            var w = new Wardrobe(Look(1), "hat_none") { Hold = hold, LoseAppearanceResponse = true };
            w.Pick(LockerViewModel.FaceRowId, 402);
            w.Reopen();
            hold.TrySetResult();

            Assert.IsFalse(w.Vm.Busy.CurrentValue);
            w.Pick(LockerViewModel.HairStyleRowId, 502);

            Assert.AreEqual("1/0/402/502", w.Sent[w.Sent.Count - 1]);
        }

        [TestCase(LockerViewModel.BodyRowId)]
        [TestCase(LockerViewModel.CharacterRowId)]
        public void 무엇을_썼는지_모르면_몸과_캐릭터를_바꾸지_않고_알린다(int row)
        {
            var w = new Wardrobe(Look(1), "hat_none", economyKnown: false);
            w.Pick(row, 2);
            CollectionAssert.IsEmpty(w.Sent, "고글이 말없이 사라지거나 생기면 안 된다");
            Assert.IsNotEmpty(w.Vm.Message.CurrentValue);
            Assert.IsFalse(w.Vm.Busy.CurrentValue);
        }

        [Test]
        public void 이_앱이_모르는_번호가_저장돼_있어도_보이는_것을_누르면_정말_그것이_된다()
        {
            var face = new Wardrobe(Look(1, 499), "hat_none");
            face.Pick(LockerViewModel.FaceRowId, 401);
            CollectionAssert.AreEqual(new[] { "1/0/401/0" }, face.Sent);

            var character = new Wardrobe(new CharacterAppearance(103, 202, 1, 399, 0, 0), "hat_none");
            character.Pick(LockerViewModel.CharacterRowId, 1);
            CollectionAssert.AreEqual(new[] { "1/0/0/0" }, character.Sent);
        }

        [Test]
        public void 몸을_못_바꿔도_보이는_모습은_그대로다()
        {
            var w = new Wardrobe(Look(1), "hat_none") { RefuseAppearance = true };
            var before = w.Shown;
            w.Pick(LockerViewModel.BodyRowId, 2);
            Assert.AreEqual(before, w.Shown);
        }

        [TestCase("hat_bare", true)]
        [TestCase("hat_goggles", true)]
        [TestCase("hat_cube_red", false)]
        public void 캐릭터를_고르면_섞은_것이_모두_풀리고_산_모자는_남는다(string hat, bool resetsHat)
        {
            var w = new Wardrobe(Look(2, 401, 501), hat);

            w.Pick(LockerViewModel.CharacterRowId, (int)ChibiBodyStyle.Girl);

            CollectionAssert.AreEqual(resetsHat ? new[] { "2/0/0/0", "u-hat_none" } : new[] { "2/0/0/0" }, w.Sent);
            Assert.AreEqual(ChibiBodyStyles.OriginalParts(ChibiBodyStyle.Girl), w.Shown);
            Assert.AreEqual("소녀", RowOf(w.Vm, LockerViewModel.CharacterRowId).EquippedName);
        }

        [Test]
        public void 전부_기본으로는_부위도_몸의_원래_것으로()
        {
            var w = new Wardrobe(new CharacterAppearance(101, 201, 2, 0, 401, 501), "hat_goggles");
            w.Vm.ResetAllAsync().Forget();
            CollectionAssert.AreEqual(new[] { "2/0/0/0", "u-hat_none" }, w.Sent);
            Assert.AreEqual(ChibiBodyStyles.OriginalParts(ChibiBodyStyle.Girl), w.Shown);
        }

        //  모르는 칸을 보내면 옛 백엔드는 요청을 통째로 거절한다.
        [Test]
        public void 부위_칸이_없는_옛_백엔드면_줄을_숨기고_칸을_빼고_보낸다()
        {
            var seen = new List<SetCharacterAppearanceRequest>();
            var users = new FakeUserDataStore { user = new User { id = "me" } };
            var store = new EconomyStore(users, Catalog, (userId, ct) => new UniTaskCompletionSource<GetEconomyResponse>().Task);
            var appearance = new CharacterAppearanceStore(users, (userId, ct) => UniTask.FromResult(AppearanceOk(103, 202, 1, null, null, null)));
            appearance.RefreshAsync(CancellationToken.None).Forget();
            var vm = new LockerViewModel(store, Catalog, users, appearance, Palette, null, SaveAppearance(seen));

            CollectionAssert.AreEqual(new[] { "캐릭터", "피부색", "머리색" },
                System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(vm.Rows.CurrentValue, x => x.IsAppearance), x => x.SlotName));
            vm.SelectSlot(LockerViewModel.CharacterRowId);
            vm.SelectItemAsync(2).Forget();
            string json = GameFramework.Http.HttpJson.SerializeObject(seen[0]);
            foreach (var name in new[] { "headShapeId", "faceStyleId", "hairStyleId" }) StringAssert.DoesNotContain(name, json);
        }

        //  실제 UXML·USS로 라커룸을 열어 본다. 키가 작은 화면이라 아래쪽 칸은 스크롤해야 보인다.
        private static void WithOpenView(LockerViewModel vm, Action<UnityEngine.UIElements.VisualElement> check)
        {
            var settings = UnityEngine.ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            var host = new UnityEngine.GameObject("locker-view-test") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
            var view = new LockerView(vm);
            try
            {
                var document = host.AddComponent<UnityEngine.UIElements.UIDocument>();
                document.panelSettings = settings;
                var root = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.VisualTreeAsset>("Assets/UI/Locker/LockerView.uxml").Instantiate();
                foreach (var uss in new[] { "Assets/UI/Kit/Kit.uss", "Assets/UI/Shell/ShellView.uss", "Assets/UI/Shop/ShopView.uss", "Assets/UI/Locker/LockerView.uss" })
                    root.styleSheets.Add(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.StyleSheet>(uss));
                root.style.position = UnityEngine.UIElements.Position.Absolute;
                root.style.width = 1920;
                root.style.height = 1080;
                document.rootVisualElement.Add(root);
                view.Initialize(root);
                view.OnOpen();
                root.panel.Pick(UnityEngine.Vector2.zero);
                check(root);
            }
            finally
            {
                view.OnClose();
                view.Dispose();
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void 장착_중_바로가기를_누르면_그_칸을_고르고_목록이_거기까지_내려간다()
        {
            var items = new List<OwnedCosmeticDto>();
            foreach (var slot in Catalog.Slots) items.Add(Own("u-" + slot.Id, Catalog.DefaultOf(slot.Id)));
            var (vm, _) = NewViewModel(Array.Empty<LoadoutSlotDto>(), items.ToArray());
            WithOpenView(vm, root =>
            {
                var slots = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.ScrollView>(root, "locker-slots");
                var loadout = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.ScrollView>(root, "locker-loadout");
                Assert.Greater(slots.contentContainer.layout.height, slots.contentViewport.layout.height, "이 시험은 목록이 화면보다 길어야 뜻이 있다");
                var last = loadout[loadout.childCount - 1];
                int slotId = (int)last.userData;

                using (var evt = UnityEngine.UIElements.NavigationSubmitEvent.GetPooled())
                {
                    evt.target = last;
                    last.SendEvent(evt);
                }

                Assert.AreEqual(slotId, vm.SelectedSlotId.CurrentValue);
                Assert.Greater(slots.scrollOffset.y, 0f);
            });
        }

        [Test]
        public void 아직_못_받았으면_보유한_아이템이_없다고_하지_않는다()
        {
            var users = new FakeUserDataStore { user = new User { id = "me" } };
            GetEconomyResponse response = new GetEconomyResponse { code = 1 };
            var store = new EconomyStore(users, Catalog, (userId, ct) => UniTask.FromResult(response));
            var appearance = new CharacterAppearanceStore(users, (userId, ct) => UniTask.FromResult(AppearanceOk(101, 201)));
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            try
            {
                var vm = new LockerViewModel(store, Catalog, users, appearance, Palette, null, null);
                WithOpenView(vm, root =>
                {
                    var empty = UnityEngine.UIElements.UQueryExtensions.Q(root, "locker-empty");
                    var count = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(root, "locker-count");
                    Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, empty.style.display.value, "조회 실패");
                    Assert.AreEqual("", count.text, "모르는 개수를 0이라고 하지 않는다");

                    response = new GetEconomyResponse
                    {
                        code = ResponseCode.SUCCESS,
                        wallets = Array.Empty<WalletDto>(),
                        progress = new ProgressDto { level = 1 },
                        loadout = Array.Empty<LoadoutSlotDto>(),
                        owned = Array.Empty<OwnedCosmeticDto>(),
                    };
                    store.RefreshAsync(CancellationToken.None).Forget();
                    Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, empty.style.display.value, "받았는데 정말 없으면 알린다");
                    Assert.AreEqual("0개 보유", count.text);
                });
            }
            finally { UnityEngine.TestTools.LogAssert.ignoreFailingMessages = false; }
        }

        //  이 버튼은 피부·머리색도 되돌린다 — 장비만 되돌린다고 읽히면 고른 색을 잃는다.
        [Test]
        public void 초기화_버튼은_장비만이라고_말하지_않는다()
        {
            var uxml = System.IO.File.ReadAllText("Assets/UI/Locker/LockerView.uxml");
            StringAssert.Contains("text=\"전부 기본으로\"", uxml);
            StringAssert.DoesNotContain("기본 장비로", uxml);
        }
    }
}
