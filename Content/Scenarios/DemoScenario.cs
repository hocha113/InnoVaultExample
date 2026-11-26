using InnoVault.Scenarios;
using InnoVault.Scenarios.Presets;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;
using Terraria;
using Terraria.Chat;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.IO;
using Terraria.Localization;
using Terraria.WorldBuilding;

namespace InnoVaultExample.Content.Scenarios
{
    //一个拥有独立舞台的场景：1200×600 的平地，每次进入都重新生成，离开时删掉舞台文件。
    //进入与返回用开发者指令：/vaultdebug scenario travel DemoScenario [Arch]、/vaultdebug scenario home
    //
    //演示的组件：
    //ScenarioStage 声明舞台；ScenarioAnchors 给出入口与石拱两个落点（travel 的第二个参数选落点）；
    //ScenarioRules 把时间钉在正午、关掉天气事件刷怪与城镇 NPC，魔镜一类的回城物品改为回到主世界，死亡后回到入口；
    //ScenarioCamera 把舞台按 200 格宽切成房间，走过房间边界时镜头平移过去；ScenarioEnvironment 换音乐；
    //ScenarioCurtain 让幕布慢一点合上与拉开；ScenarioMap 进入时揭开整块舞台的地图；
    //DemoLoadingScreen 画加载画面；InheritVanillaProgress 进入时继承主世界的困难模式与首领击败记录；
    //PauseMenuReturn 在暂停菜单下方加一个返回主世界的按钮；最后是一棵挂在区域下面的子树，演示节点树与作用范围
    //
    //地面放在 worldSurface 之上，玩家站的地方按"地表"算，能看到天空；
    //最底下 200 行在原版里永远是地狱（区域、背景、光照），这里的地面离它很远
    //
    //多人模式下舞台是整个服务器共享的：任何一个客户端发起 travel，服务器换掉自己的世界，所有玩家不断线地一起过来。
    //生成步骤只在服务器上跑；这里的规则没有挂区域，所以时间、天气、事件、城镇 NPC 由服务器按它执行；
    //镜头、音乐、地图、加载画面在每个客户端上各自生效。这些都不需要额外的代码。
    //唯一为多人加的是下面的“出发倒计时”：用裁决钩子决定一个人想回主世界时要不要立刻带走所有人
    //
    //A scenario that owns its own stage: a flat 1200x600 map, regenerated on every
    //entry and deleted on leave. Travel with the developer commands
    //"/vaultdebug scenario travel DemoScenario [Arch]" and "/vaultdebug scenario home"
    //
    //Components shown: ScenarioStage declares the stage; ScenarioAnchors gives two
    //landing points (the entry and the arch; travel's second argument picks one);
    //ScenarioRules pins the time to noon, turns off weather, events, spawns and town
    //NPCs, sends recall items home and respawns at the entry; ScenarioCamera cuts the
    //stage into 200-tile rooms and pans across room borders; ScenarioEnvironment swaps
    //the music; ScenarioCurtain slows the curtain down; ScenarioMap reveals the whole
    //stage on entry; DemoLoadingScreen draws the loading screen; InheritVanillaProgress
    //copies the main world's hardmode and boss records in on entry; PauseMenuReturn
    //adds a return button under the pause menu; last comes a subtree under an area,
    //showing the node tree and scoping
    //
    //The floor sits above worldSurface so the play area counts as surface and the
    //sky shows; vanilla always treats the bottom 200 rows as the underworld, so the
    //floor stays well clear of them
    //
    //In multiplayer the stage is shared by the whole server: when any client starts
    //a travel, the server swaps its own world and every player comes along without
    //reconnecting. Generation passes run on the server only; the rules here have no
    //area, so the server enforces time, weather, events and town NPCs from them;
    //camera, music, map and loading screen take effect on each client. None of that
    //needs extra code. The one multiplayer addition is the "departure countdown"
    //below: an authorization hook deciding whether one player wanting to go home
    //takes everybody along at once
    internal sealed class DemoScenario : VaultScenario
    {
        private const int Width = 1200;
        private const int Height = 600;
        private const int FloorY = 240;

        protected override void Compose(ScenarioComposer composer) {
            composer.Add(new ScenarioStage(Width, Height) {
                Persistence = StagePersistence.Transient,
                SurfaceLevel = FloorY + 20,
                RockLevel = FloorY + 80,
                Passes = passes => passes.Add(new DemoTerrainPass()),
            })
            .Add(new ScenarioAnchors {
                { ScenarioAnchors.Entry, new Point(Width / 2, FloorY) },
                { "Arch", new Point(Width / 2 + 45, FloorY - 12) },
            })
            .Add(new ScenarioRules {
                FixedTime = 27000,
                FixedDayTime = true,
                NoWeather = true,
                NoEvents = true,
                NoNaturalSpawns = true,
                NoTownNPCs = true,
                RecallBehavior = ScenarioSpawnBehavior.ReturnHome,
                RespawnBehavior = ScenarioSpawnBehavior.Anchor,
            })
            .Add(new ScenarioCamera {
                Bounds = ScenarioCameraBounds.Rooms,
                Area = new Rectangle(41, 0, Width - 82, FloorY + 40),
                RoomSize = new Point(200, FloorY + 40),
            })
            .Add(new ScenarioEnvironment {
                Music = MusicID.OtherworldlyDay,
            })
            .Add(new ScenarioCurtain { CloseFrames = 30, OpenFrames = 40 })
            .Add(new ScenarioMap { RevealMap = true })
            .Add(new DemoLoadingScreen())
            .Add(new InheritVanillaProgress { WriteBack = true })
            .Add(new PauseMenuReturn());

            //节点可以挂在节点下面，一个场景就是一棵节点树。挂在区域下面的节点只对身在那片区域里的玩家生效：
            //石拱一带重力减半、换一首曲子，走出去就恢复。区域声明为 Local，只管自己的子节点；
            //不这样写的话，第一个直接挂在场景上的区域会成为主区域，上面那些规则、镜头与音乐就只在石拱一带生效了。
            //节点有名字，可以按路径取用与开关：/vaultdebug scenario tree 打印这棵树，
            //"/vaultdebug scenario node Arch off" 关掉石拱这棵子树（代码里是 GetNode<ScenarioArea>("Arch").Enabled = false）。
            //多人下在服务器上改，开关随场景状态同步给客户端
            //
            //Nodes can hang under nodes: a scenario is a tree of them. Nodes under an area
            //only apply to players standing inside it: half gravity and another track
            //around the arch, back to normal on the way out. The area is declared Local,
            //so it only scopes its own children; without that, the first area attached
            //straight to the scenario becomes its primary area, and the rules, camera and
            //music above would only apply around the arch. Nodes have names and can be
            //fetched and switched by path: "/vaultdebug scenario tree" prints the tree and
            //"/vaultdebug scenario node Arch off" turns the arch subtree off (in code:
            //GetNode<ScenarioArea>("Arch").Enabled = false). In multiplayer switch it on
            //the server; the switch reaches clients with the scenario state
            composer.Add(new ScenarioArea(new Rectangle(Width / 2 + 20, FloorY - 40, 50, 42)) { Name = "Arch", Local = true }.With(
                new ScenarioRules { Gravity = 0.5f },
                new ScenarioEnvironment { Music = MusicID.OtherworldlySpace }));
        }

        //——多人下的门阀示例：出发倒计时——
        //框架的缺省是谁发起换舞台都立刻带走所有人；谁能发起、要不要商量，由模组自己设计，框架只给三个接口：
        //AuthorizeRequest（服务器上决定放不放行）、ScenarioDirector.Execute（稍后照原样执行一份请求）、
        //ScenarioDirector.RequestRejected（客户端得知自己的请求被拒绝，用法见 DemoArena.cs）。
        //这里用前两个做一个最简单的约定：有人想回主世界（回城物品，或 /vaultdebug scenario home）时先不放行，
        //全服提示并开始 10 秒倒计时；在场的玩家都发起过同样的请求就立刻出发，否则倒计时结束后由服务器照第一份请求执行。
        //状态写在实例字段里，只属于这一次进入；这两个钩子只在服务器上起作用，单人模式下回城照旧立刻返回
        //
        //-- A multiplayer gate: the departure countdown --
        //By default whoever starts a travel takes everybody along at once; who may
        //start one and whether to ask the others is the mod's call, and the framework
        //only offers three hooks: AuthorizeRequest (the server accepts or refuses),
        //ScenarioDirector.Execute (run a request later, as it was) and
        //ScenarioDirector.RequestRejected (a client learns its request was refused;
        //see DemoArena.cs). The first two make this simple agreement: when someone
        //wants to go home (a recall item, or /vaultdebug scenario home) the request is
        //held back, everybody is told and a 10 second countdown starts; once every
        //player present has asked for the same thing they leave at once, otherwise the
        //server runs the first request when the countdown ends. The state lives in
        //instance fields, so it belongs to this visit only; both hooks only act on the
        //server, and in single player a recall still goes home immediately
        private const int DepartureDelay = 10 * 60;

        private readonly HashSet<int> _ready = [];
        private ScenarioRequest _departure;
        private int _departureTimer;

        protected override bool AuthorizeRequest(ScenarioRequest request) {
            //这个钩子在两种请求里都会被问到：有人想进入这个场景（在新组合出的实例上，request.Instance 是自己），
            //以及有人想离开这个场景（在当前实例上，request.From 是自己）。进入不设门阀，只管离开
            //
            //The hook is asked in two cases: someone wants to enter this scenario (on the
            //freshly composed instance, request.Instance is this) and someone wants to
            //leave it (on the current instance, request.From is this). Entering is not
            //gated; only leaving is
            if (request.Kind != ScenarioRequestKind.Travel || !ReferenceEquals(request.From, this)) {
                return true;
            }
            if (_departure == null) {
                _departure = request;
                _departureTimer = 0;
                _ready.Clear();
            }
            bool newlyReady = _ready.Add(request.Requester);
            int present = CountPlayers(out int ready);
            if (ready >= present) {
                _departure = null;
                return true;
            }
            if (newlyReady) {
                //发本地化键而不是拼好的文字：每个客户端按自己的语言显示
                //
                //Send the localization key, not finished text: each client shows it in its own language
                ChatHelper.BroadcastChatMessage(NetworkText.FromKey("Mods.InnoVaultExample.Scenarios.DemoScenario.DepartureCountdown",
                    Main.player[request.Requester].name, (DepartureDelay - _departureTimer) / 60, ready, present), Color.LightSkyBlue);
            }
            return false;
        }

        protected override void Update() {
            //Update 在每一端都会执行，倒计时只由服务器走
            //
            //Update runs on every endpoint; only the server counts down
            if (!IsAuthority || _departure == null || ++_departureTimer < DepartureDelay) {
                return;
            }
            ScenarioRequest request = _departure;
            _departure = null;
            //照当初那份请求执行，不再经过裁决钩子；此刻还能不能换舞台由框架重新校验
            //
            //Run the request as it was; hooks are not asked again, and the framework
            //re-checks whether a travel can start right now
            ScenarioResult result = ScenarioDirector.Execute(request);
            if (!result.Accepted) {
                Mod.Logger.Info($"[DemoScenario] The delayed return to the main world was rejected: {result}");
            }
        }

        private int CountPlayers(out int ready) {
            int present = 0;
            ready = 0;
            for (int i = 0; i < Main.maxPlayers; i++) {
                if (!Main.player[i].active) {
                    continue;
                }
                present++;
                if (_ready.Contains(i)) {
                    ready++;
                }
            }
            return present;
        }

        //生成步骤和原版的 GenPass 一样写；框架只跑场景自己声明的步骤，
        //不会把其他模组给原版世界准备的生成内容混进来
        //
        //Generation steps are ordinary GenPass subclasses; the framework only runs
        //the passes the scenario declares, never other mods' vanilla-world passes
        private sealed class DemoTerrainPass : GenPass
        {
            public DemoTerrainPass() : base("InnoVaultExample: Demo Terrain", 1.0) { }

            protected override void ApplyPass(GenerationProgress progress, GameConfiguration configuration) {
                progress.Message = Language.GetTextValue("Mods.InnoVaultExample.Scenarios.DemoScenario.Terrain");
                for (int x = 0; x < Width; x++) {
                    progress.Set((double)x / Width);
                    for (int y = FloorY; y < Height; y++) {
                        Tile tile = Main.tile[x, y];
                        tile.HasTile = true;
                        tile.TileType = y == FloorY ? TileID.Grass : y < FloorY + 80 ? TileID.Dirt : TileID.Stone;
                    }
                }
                //一座石拱，给镜头和跳跃一点参照
                //A stone arch as a landmark for jumping and the camera
                for (int x = Width / 2 + 30; x < Width / 2 + 60; x++) {
                    for (int y = FloorY - 12; y < FloorY - 9; y++) {
                        Tile tile = Main.tile[x, y];
                        tile.HasTile = true;
                        tile.TileType = TileID.GrayBrick;
                    }
                }
                for (int x = 0; x < Width; x++) {
                    for (int y = FloorY - 12; y < Height; y++) {
                        WorldGen.TileFrame(x, y, resetFrame: true, noBreak: true);
                    }
                }
            }
        }

        //加载画面：铺满黑底，中间一行原版加载文字，生成阶段多画一条进度条。
        //进入这个场景、以及从它返回主世界时都会用它
        //
        //Loading screen: a black fill, the vanilla status line in the middle, and a
        //progress bar while generating. Used both when entering and when leaving
        private sealed class DemoLoadingScreen : ScenarioLoadingScreen
        {
            public override int Music => MusicID.OtherworldlyDay;

            public override void Draw(SpriteBatch spriteBatch, in ScenarioLoadingContext context) {
                Texture2D pixel = TextureAssets.MagicPixel.Value;
                spriteBatch.Draw(pixel, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), Color.Black);

                string text = context.PassMessage ?? context.Status;
                Vector2 size = FontAssets.DeathText.Value.MeasureString(text) * 0.6f;
                Vector2 center = new(Main.screenWidth / 2f, Main.screenHeight / 2f);
                Utils.DrawBorderStringFourWay(spriteBatch, FontAssets.DeathText.Value, text,
                    center.X - size.X / 2f, center.Y - size.Y, Color.White, Color.Black, Vector2.Zero, 0.6f);

                if (context.OverallProgress is double progress) {
                    Rectangle bar = new((int)(center.X - 200), (int)(center.Y + 20), 400, 8);
                    spriteBatch.Draw(pixel, bar, Color.DimGray);
                    spriteBatch.Draw(pixel, new Rectangle(bar.X, bar.Y, (int)(bar.Width * MathHelper.Clamp((float)progress, 0f, 1f)), bar.Height), Color.White);
                }
            }
        }
    }
}
