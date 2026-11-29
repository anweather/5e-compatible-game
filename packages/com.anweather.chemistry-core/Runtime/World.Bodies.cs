// The world's modes and their bodies (D22, docs/design/minigames.md). The installed modes, in install order, and the
// places the world calls them: their slots in the save, the casts checksum text and the dragon's start; a map laid; a
// chunk the dragon put back; a spell striking or landing on a body; acts of a kind the world doesn't know; a mode
// command (WorldModeCommand.cs), to the first mode that takes it. A world loads before its modes are installed, so it
// keeps the save it read until the first tick and gives each mode its part as it's installed. The bodies' step is
// golf's ball's, grown from sandbox/src/golf.ts: each tick, after the boulders, a moving body of each mode (modes in
// install order, a mode's bodies in its order) moves when its time comes, a cell at a time, as many as its mode's
// BodySteps, along its heading if it has one (Body.Next) or its Dir. In the air it carries over water and hills and
// turns back off what blocks it; on the ground it rolls on, paying a cell and the climb, getting the drop back, turns
// back off rock (a cell of roll lost) and runs on downhill the four ways when it slows. It keeps to active cells in
// bounds that its mode lets it into. A body that's moving keeps the chunks round it active as a character does
// (WithMovingBodies, which the chunk plans add to the characters they're given), so a long drive never runs off the
// active land. All whole numbers.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Chem
{
    public sealed partial class World
    {
        readonly List<WorldMode> installed = new List<WorldMode>();
        JObject unclaimed;

        public IReadOnlyList<WorldMode> InstalledModes => installed;

        public T Mode<T>() where T : WorldMode
        {
            foreach (var m in installed)
                if (m is T found) return found;
            return null;
        }

        public void Install(WorldMode mode)
        {
            if (mode == null) throw new ArgumentNullException(nameof(mode));
            if (mode.World != this) throw new ArgumentException("Those modes were made for another world", nameof(mode));
            foreach (var m in installed)
                if (m.GetType() == mode.GetType()) throw new InvalidOperationException($"This world already has its {mode.GetType().Name}");
            installed.Add(mode);
            mode.LoadSlot(unclaimed);
        }

        public void InstallModesOf(World other)
        {
            if (other == null) throw new ArgumentNullException(nameof(other));
            foreach (var m in other.installed) Install(m.MadeFor(this));
        }

        void ModesStepping() => unclaimed = null;

        void SaveModes(JObject save)
        {
            foreach (var m in installed) m.SaveSlot(save);
        }

        public IEnumerable<WorldMode> PartModes()
        {
            foreach (var m in installed)
                if (m.PartName != null) yield return m;
        }

        string ModesText()
        {
            if (installed.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            foreach (var m in installed) sb.Append(m.SlotText());
            return sb.ToString();
        }

        void KeepModesStart()
        {
            foreach (var m in installed) m.KeepStart();
        }

        void SaveModesStart(JObject start)
        {
            foreach (var m in installed) m.SaveStart(start);
        }

        void ResetModesChunk(Chunk ch)
        {
            foreach (var m in installed) m.ChunkReset(ch.X, ch.Y);
        }

        public void MapLaid(string dir)
        {
            foreach (var m in installed) m.MapLaid(dir);
        }

        WorldMode ModeOfAct(string kind, string what)
        {
            foreach (var m in installed)
                if (m.KnowsAct(kind, what)) return m;
            return null;
        }

        public IReadOnlyList<(int x, int y)> WithMovingBodies(IReadOnlyList<(int x, int y)> characters)
        {
            List<(int x, int y)> all = null;
            foreach (var m in installed)
                foreach (var b in m.Bodies)
                {
                    if (!b.Moving || !m.BodyMoves(b)) continue;
                    all ??= new List<(int x, int y)>(characters ?? Array.Empty<(int x, int y)>());
                    all.Add((b.X, b.Y));
                }
            return all ?? characters;
        }

        public void ApplyMode(ModeCommand command)
        {
            FinishTick();
            foreach (var m in installed)
                if (m.Apply(command)) return;
        }

        string ModesActStays(string kind)
        {
            foreach (var m in installed)
                if (m.ActStays(kind) is string why) return why;
            return null;
        }

        internal void BodiesStruck(SpellDef s, int x, int y, int dir)
        {
            foreach (var m in installed)
                foreach (var b in m.Bodies)
                    if (b.X == x && b.Y == y) m.SpellStruck(b, s, dir);
        }

        void BodiesLanded(SpellDef s, List<(int x, int y)> cells, (int x, int y) landed, int dir, int charge)
        {
            foreach (var m in installed)
                foreach (var b in m.Bodies)
                    if (cells.Contains((b.X, b.Y))) m.SpellLanded(b, s, cells, landed, dir, charge);
        }

        void TickBodies()
        {
            foreach (var m in installed)
            {
                var bodies = m.Bodies;
                for (int i = 0; i < bodies.Count; i++)
                {
                    var b = bodies[i];
                    if (!b.Moving || !m.BodyMoves(b) || ++b.Age % m.BodyEvery(b) != 0) continue;
                    for (int step = 0; b.Moving && m.BodyMoves(b) && step < Math.Max(1, m.BodySteps(b)); step++)
                        if (b.Carry > 0 ? Fly(m, b) : RollBody(m, b))
                        {
                            m.BodyStopped(b);
                            break;
                        }
                }
            }
        }

        bool Fly(WorldMode m, Body b)
        {
            var (dx, dy, err) = b.Next();
            int nx = b.X + dx, ny = b.Y + dy;
            if (!MayEnter(m, b, nx, ny))
            {
                m.BodyLeft(b);
                return false;
            }
            if (IsBlocking(At(nx, ny))) b.TurnBack();
            else
            {
                b.X = FoldX(nx);
                b.Y = FoldY(ny);
                b.Err = err;
            }
            if (--b.Carry != 0) return false;
            return !m.BodyArrived(b) && !b.Moving;
        }

        bool RollBody(WorldMode m, Body b)
        {
            var (dx, dy, err) = b.Next();
            int nx = b.X + dx, ny = b.Y + dy;
            if (!MayEnter(m, b, nx, ny))
            {
                m.BodyLeft(b);
                return false;
            }
            if (IsBlocking(At(nx, ny)))
            {
                b.TurnBack();
                b.Roll--;
                m.BodyBounced(b, nx, ny);
            }
            else
            {
                int step = Rules.Sim.WaterUnitsPerStep, rise = GroundUnits(nx, ny) - GroundUnits(b.X, b.Y);
                int cost = rise > 0 ? 1 + (rise + step - 1) / step : 1;
                if (cost > b.Roll) b.Roll = 0;
                else
                {
                    b.X = FoldX(nx);
                    b.Y = FoldY(ny);
                    b.Err = err;
                    b.Roll += -cost + (rise < 0 ? -rise / step : 0);
                    if (m.BodyArrived(b)) return false;
                }
            }
            if (b.Roll <= 0) Downhill(m, b);
            return !b.Moving;
        }

        void Downhill(WorldMode m, Body b)
        {
            b.Roll = 0;
            int best = -1, bestLevel = GroundUnits(b.X, b.Y);
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = b.X + DirX(dir), ny = b.Y + DirY(dir);
                if (!MayEnter(m, b, nx, ny) || IsBlocking(At(nx, ny))) continue;
                int level = GroundUnits(nx, ny);
                if (level >= bestLevel) continue;
                best = dir;
                bestLevel = level;
            }
            if (best < 0) return;
            b.Steer(best);
            b.Roll = 1;
        }

        bool MayEnter(WorldMode m, Body b, int x, int y) => InBounds(x, y) && IsActiveAt(x, y) && m.BodyMayEnter(b, x, y);
    }
}
