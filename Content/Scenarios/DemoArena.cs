using InnoVault;
using InnoVault.Scenarios;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace InnoVaultExample.Content.Scenarios
{
    //一个不拥有舞台的区域场景：在当前舞台里发起者所在的位置临时搭一座 80×40 的竞技场，停用时原样还原。
    //开始与结束用开发者指令：/vaultdebug scenario activate DemoArena、/vaultdebug scenario deactivate DemoArena
    //代码里发起时用 setup 传位置：ScenarioDirector.Activate<DemoArena>(arena => arena.Origin = origin)
    //
    //演示的组件：
    //ScenarioArea 圈出范围，进入后不让离开（Contain）；ScenarioRestore 激活时记下这块地方，停用时写回（中途保存退出或强退，
    //下次进入这个世界时先按日志还原）；ScenarioProtection 禁止玩家挖放敲炸；ScenarioRules 区域里关掉自然刷怪、定在午夜；
    //ScenarioCamera 把镜头框在竞技场里并拉近一点；ScenarioMap 区域里关掉地图；ScenarioAnchors 给竞技场地面一个落点；
    //SpawnSource 生成的史莱姆归这个场景所有，停用时一并清除
    //
    //多人模式下场景由服务器裁决，每个客户端上有一份同样的实例，所有钩子在每一端都会执行。这个文件里各有一处对应的写法：
    //1. 激活参数写成 [SyncVar] 成员（Origin）：setup 只在发起的那一端执行，其他端靠同步成员在 Compose 之前拿到参数；
    //2. 改物块、生成 NPC 这类只该发生一次的事先判断 IsAuthority（单人与服务器为真），直接改写物块之后调用 ScenarioDirector.SyncRegion；
    //3. 只属于本地玩家的事（传送、地图刷新）在客户端做，并且只对站在范围里的本地玩家做；
    //4. 客户端发来的请求经 AuthorizeRequest 把关：参数是客户端给的，要自己校验。
    //另外，刷怪规则按玩家生效（只管场内的玩家）；时间是整块舞台共享的状态，区域场景把它定在午夜，多人下只改场内玩家自己客户端上的画面
    //
    //A stageless area scenario: builds an 80x40 arena around whoever started it inside
    //the current stage and puts everything back when it ends. Start and stop it with
    //"/vaultdebug scenario activate DemoArena" and "/vaultdebug scenario deactivate DemoArena";
    //from code, pass the position through setup: ScenarioDirector.Activate<DemoArena>(arena => arena.Origin = origin)
    //
    //Components shown: ScenarioArea marks the space and keeps the player inside (Contain);
    //ScenarioRestore records the area on activation and writes it back on deactivation
    //(after a save & quit or crash mid-scenario, the next load restores it from the
    //journal); ScenarioProtection stops mining, placing, hammering and explosions;
    //ScenarioRules turns off natural spawns and pins midnight inside the area;
    //ScenarioCamera frames the arena and zooms in a little; ScenarioMap turns the map
    //off inside; ScenarioAnchors marks the arena floor; slimes spawned through
    //SpawnSource belong to the scenario and are removed with it
    //
    //In multiplayer the server owns the scenario, every client holds a mirror of the
    //instance, and every hook runs on every endpoint. This file shows the four habits
    //that follow from it:
    //1. Activation arguments are [SyncVar] members (Origin): setup only runs where the
    //   call was made; the other endpoints get the arguments before their Compose.
    //2. Once-only work (tile edits, spawning NPCs) is guarded by IsAuthority (true in
    //   single player and on the server); after writing tiles directly, call
    //   ScenarioDirector.SyncRegion.
    //3. Things that belong to the local player (teleport, map refresh) happen on
    //   clients, and only for a local player standing inside the area.
    //4. Requests from clients pass through AuthorizeRequest: their arguments come from
    //   the client, so validate them.
    //Also: spawn rules apply per player (only to players inside); time is stage-wide
    //state, so an area scenario pinning midnight only changes the picture on the
    //clients of the players inside
    internal sealed class DemoArena : VaultScenario
    {
        private const int Width = 80;
        private const int Height = 40;

        //左上角（物块坐标），X 为负表示没有指定。它是激活参数，所以标上 [SyncVar]：
        //联机时随请求发给服务器，再随场景同步给每个客户端，在各端的 Compose 之前就已经套用
        //
        //Top-left corner in tiles; a negative X means "not given". It is an activation
        //argument, hence [SyncVar]: in multiplayer it travels with the request to the
        //server and with the scenario to every client, applied before their Compose
        [SyncVar]
        public Point Origin { get; set; } = new(-1, -1);

        private Rectangle _bounds;

        protected override void Compose(ScenarioComposer composer) {
            if (Origin.X < 0) {
                //没有指定位置：以发起者为中心，玩家站在竞技场地面附近。只有发起的这一端会走到这里，定下来的值写回 Origin，
                //其他端拿到的就是它。专用服务器自己发起时没有本地玩家，改用世界出生点
                //
                //No position given: centre on whoever started it, standing near the arena
                //floor. Only the initiating endpoint gets here and writes the result back
                //to Origin, which is what the other endpoints receive. A dedicated server
                //has no local player and falls back to the world spawn
                Point center = Main.dedServ ? new Point(Main.spawnTileX, Main.spawnTileY) : Main.LocalPlayer.Center.ToTileCoordinates();
                Origin = center - new Point(Width / 2, Height - 6);
            }
            Origin = new Point(
                Utils.Clamp(Origin.X, 42, Main.maxTilesX - Width - 42),
                Utils.Clamp(Origin.Y, 42, Main.maxTilesY - Height - 42));
            _bounds = new Rectangle(Origin.X, Origin.Y, Width, Height);

            composer.Add(new ScenarioArea(_bounds) { ExitBehavior = ScenarioAreaExit.Contain })
                .Add(new ScenarioAnchors { { "ArenaFloor", new Point(_bounds.Center.X, _bounds.Bottom - 4) } })
                .Add(new ScenarioRestore())
                .Add(ScenarioProtection.Full())
                .Add(new ScenarioRules { NoNaturalSpawns = true, FixedTime = 16200, FixedDayTime = false })
                .Add(new ScenarioCamera { Bounds = ScenarioCameraBounds.Area, MinZoom = 1.25f })
                .Add(new ScenarioMap { NoMap = true });
        }

        //多人：服务器收到客户端的激活或停用请求时调用，返回假就拒绝（发起者那边会触发 ScenarioDirector.RequestRejected）。
        //请求里的 Origin 是客户端给的，不可信：这里要求发起者本人站在场地范围里——既不让人把竞技场搭到别人家里，
        //也不让场外的人替场内的人喊停。服务器自己的代码与单人模式发起时不经过这里
        //
        //Multiplayer: called on the server for a client's activate or deactivate
        //request; returning false rejects it (the requester gets
        //ScenarioDirector.RequestRejected). Origin in the request came from the client
        //and cannot be trusted, so the requester must stand inside the arena bounds:
        //nobody can drop an arena on someone else's house, and nobody outside can
        //stop it for the players inside. Server code and single player do not come here
        protected override bool AuthorizeRequest(ScenarioRequest request) {
            Player requester = Main.player[request.Requester];
            return requester.active && _bounds.Contains(requester.Center.ToTileCoordinates());
        }

        //组件的 OnActivate 先于场景执行：这里运行时还原区已经记下了原貌
        //
        //Component OnActivate runs before the scenario's: the restore area has already
        //recorded the original tiles by the time this runs
        protected override void OnActivate(ScenarioTransition transition) {
            //这个钩子在服务器与每个客户端上都会执行，搭建只能在裁决端做一次
            //
            //This hook runs on the server and on every client; build on the authority only
            if (IsAuthority) {
                using (ScenarioProtection.Bypass()) {
                    for (int x = _bounds.Left; x < _bounds.Right; x++) {
                        for (int y = _bounds.Top; y < _bounds.Bottom; y++) {
                            Tile tile = Main.tile[x, y];
                            bool shell = x < _bounds.Left + 2 || x >= _bounds.Right - 2 || y >= _bounds.Bottom - 3;
                            tile.ClearEverything();
                            if (shell) {
                                tile.HasTile = true;
                                tile.TileType = TileID.GrayBrick;
                            }
                            tile.WallType = WallID.GrayBrick;
                        }
                    }
                    WorldGen.RangeFrame(_bounds.Left - 1, _bounds.Top - 1, _bounds.Right + 1, _bounds.Bottom + 1);
                }
                //直接写 Tile 不经过原版的放置与挖掘，没有任何同步：让服务器把这片范围重新发给客户端（单人下什么都不做）。
                //服务器先发物块再发“场景已激活”，客户端走到这个钩子时竞技场已经在它的世界里了
                //
                //Writing Tile directly bypasses vanilla placing and mining, so nothing is
                //synced: ask the server to resend this rectangle to clients (a no-op in
                //single player). The tiles go out before the "scenario activated" message,
                //so the arena is already there when a client reaches this hook
                ScenarioDirector.SyncRegion(new Rectangle(_bounds.X - 1, _bounds.Y - 1, _bounds.Width + 2, _bounds.Height + 2));
            }
            if (!Main.dedServ) {
                Main.refreshMap = true;
            }
        }

        protected override void OnStart() {
            //生成 NPC 是玩法逻辑，只在裁决端做；服务器上 NewNPC 不会自己同步，要发一次 SyncNPC。
            //归属随 NPC 的同步包带给客户端，所以 Owns(npc) 在每一端都能用；停用时由服务器清除它们
            //
            //Spawning is gameplay, so authority only; NewNPC does not sync by itself on a
            //server, hence the SyncNPC. Ownership rides on the NPC sync packet, so
            //Owns(npc) works on every endpoint; the server removes them on deactivation
            if (IsAuthority) {
                for (int i = 0; i < 3; i++) {
                    int x = (_bounds.Left + 10 + i * 25) * 16;
                    int y = (_bounds.Bottom - 5) * 16;
                    int index = NPC.NewNPC(SpawnSource, x, y, NPCID.BlueSlime);
                    if (Main.netMode == NetmodeID.Server && index < Main.maxNPCs) {
                        NetMessage.SendData(MessageID.SyncNPC, -1, -1, null, index);
                    }
                }
            }
            //把玩家挪到地面上是每个客户端各自的事：只挪站在范围里的本地玩家，场外的玩家不受影响。
            //联机时传送要告诉服务器，与混沌传送杖的写法一样
            //
            //Moving the player onto the floor is each client's own business: only the
            //local player, and only if it stands inside; players elsewhere are left
            //alone. In multiplayer the teleport is reported the way the Rod of Discord does
            if (Main.dedServ) {
                return;
            }
            Player player = Main.LocalPlayer;
            if (_bounds.Contains(player.Center.ToTileCoordinates()) && ScenarioDirector.TryFindAnchor("ArenaFloor", out Point floor)) {
                Vector2 position = floor.ToWorldCoordinates() - new Vector2(player.width / 2f, player.height);
                player.Teleport(position, TeleportationStyleID.RodOfDiscord);
                if (Main.netMode == NetmodeID.MultiplayerClient) {
                    NetMessage.SendData(MessageID.TeleportEntity, -1, -1, null, 0, player.whoAmI, position.X, position.Y, TeleportationStyleID.RodOfDiscord);
                }
            }
        }
    }

    //多人：客户端上发起的 Activate / Deactivate / Travel 是发给服务器的请求，返回的结果是 Pending；
    //服务器拒绝时，发起的那个客户端上会触发 ScenarioDirector.RequestRejected（主线程）。这里用它给玩家一行提示
    //
    //Multiplayer: Activate / Deactivate / Travel called on a client are requests to
    //the server and return Pending; when the server refuses one,
    //ScenarioDirector.RequestRejected fires on that client (main thread). This
    //turns it into a line of feedback for the player
    internal sealed class DemoArenaFeedback : ModSystem
    {
        public override void Load() {
            if (!Main.dedServ) {
                ScenarioDirector.RequestRejected += OnRejected;
            }
        }

        public override void Unload() => ScenarioDirector.RequestRejected -= OnRejected;

        private static void OnRejected(ScenarioRequestKind kind, VaultScenario template, ScenarioResult result) {
            if (template is not DemoArena) {
                return;
            }
            string text = result.Reason == ScenarioRejectReason.Unauthorized
                ? Language.GetTextValue("Mods.InnoVaultExample.Scenarios.DemoArena.NotInside")
                : Language.GetTextValue("Mods.InnoVaultExample.Scenarios.DemoArena.Rejected", result.Reason);
            Main.NewText(text, Color.Orange);
        }
    }
}
