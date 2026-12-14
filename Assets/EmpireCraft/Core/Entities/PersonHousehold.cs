using System;
using System.Collections.Generic;
using System.Text;

namespace EmpireCraft.Core
{
    public static class PersonHousehold
    {
        public static string Standing(EmpireWorld world, Person p, out bool mayReadGenealogy)
        {
            mayReadGenealogy = false;
            if (world == null || p == null) return "居民";
            var life = world.Lives.For(p);
            mayReadGenealogy = life?.MayReadTree == true;
            if (!p.Alive) return life?.Title ?? "居民";
            if (life?.Has(LifeRole.Historical | LifeRole.Heir | LifeRole.Ruler | LifeRole.Governor |
                          LifeRole.Scholar | LifeRole.Commander | LifeRole.Royal) == true) return life.Title;
            var careers = world.AW3?.Court?.Careers;
            AW3OfficialCareerRecord career = null;
            careers?.TryGetValue(p.Id, out career);
            bool reigns = p.Throne?.Ruler == p;
            bool hereditary = false;
            if (reigns && !RepublicSystem.IsRepublic(p.Throne.GetEmpire()))
            {
                var regime = p.Throne.GetRegime();
                var method = regime?.GetLeaderSelectMethod();
                hereditary = regime?.type != RegimeType.Modern &&
                    (method == null || method == LeaderSelectMethod.Default || method == LeaderSelectMethod.Succession);
            }
            if (hereditary || career?.NobleRank > 0 || EmpireCaftActorJudgeClass.IsNoble(p))
            {
                mayReadGenealogy = true;
                return reigns ? "在位君主" : "贵族";
            }
            if (career != null && career.Active && career.Track == AW3CareerTrack.Civil && !string.IsNullOrEmpty(career.CurrentOfficeId))
            {
                mayReadGenealogy = true;
                return string.IsNullOrWhiteSpace(career.CurrentOfficeTitle) ? "士大夫" : "士大夫 · " + career.CurrentOfficeTitle;
            }
            var extra = p.GetOrCreate(true);
            if (extra?.is_on_office == true && p.IsOnOffice() && p.GetOffice()?.peerageType == PeerageType.Civil)
            {
                mayReadGenealogy = true;
                return "士大夫";
            }
            return reigns ? "在位统治者" : career?.Active == true && !string.IsNullOrEmpty(career.CurrentOfficeTitle) ? career.CurrentOfficeTitle : life?.Title ?? "居民";
        }

        static string RelativeName(Person p) => p.Name + (p.Alive ? "" : "（已故）");

        public static string Immediate(EmpireWorld world, Person p)
        {
            if (p == null) return "暂无亲属登记";
            var text = new StringBuilder();
            var seen = new HashSet<int> { p.Id };
            void Add(string relation, Person relative)
            {
                if (relative == null || !seen.Add(relative.Id)) return;
                if (text.Length > 0) text.Append('\n');
                text.Append(relation).Append("　").Append(RelativeName(relative));
            }
            Add("父亲", p.Father); Add("母亲", p.Mother); Add("配偶", p.Spouse);
            foreach (var child in p.Children) Add(child?.Sex == Sex.Female ? "女儿" : "儿子", child);
            void Siblings(Person parent)
            {
                if (parent == null) return;
                foreach (var sibling in parent.Children)
                    Add(sibling?.Sex == Sex.Female ? "姐妹" : "兄弟", sibling);
            }
            Siblings(p.Father); Siblings(p.Mother);
            var seats = world?.AW3?.Court?.HaremSeats;
            if (seats != null) foreach (var seat in seats)
            {
                if (seat == null || !seat.Active) continue;
                int id = seat.RulerPersonId == p.Id ? seat.ConsortPersonId : seat.ConsortPersonId == p.Id ? seat.RulerPersonId : -1;
                if ((uint)id < world.People.Count) Add(seat.RulerPersonId == p.Id ? seat.Title : "配偶", world.People[id]);
            }
            return text.Length == 0 ? "暂无亲属登记" : text.ToString();
        }

        // Follow parent and child edges separately. A multiply-connected family has
        // one entry per person on each side; a damaged or cyclic old register terminates.
        public static string Genealogy(EmpireWorld world, Person p) => GenealogyPage(world, p, 0, out _);

        public static string GenealogyPage(EmpireWorld world, Person p, int page, out bool more)
        {
            more = false;
            Standing(world, p, out bool allowed);
            if (!allowed) return null;
            var text = new StringBuilder(p.Name);
            const int pageSize = 48;
            int start = Math.Max(0, page) * pageSize, visited = 0, printed = 0;
            bool overflow = false;
            Walk(true); Walk(false);
            more = overflow;
            if (visited == 0) text.Append("\n尚无先世或子女登记");
            return text.ToString();

            void Walk(bool upward)
            {
                var seen = new HashSet<int> { p.Id };
                var queue = new Queue<(Person person, Person from, string relation, int generation)>();
                void Enqueue(Person member, Person from, string relation, int generation)
                {
                    if (member != null && seen.Add(member.Id)) queue.Enqueue((member, from, relation, generation));
                }
                void Next(Person member, int generation)
                {
                    if (upward) { Enqueue(member.Father, member, "之父", generation); Enqueue(member.Mother, member, "之母", generation); }
                    else foreach (var child in member.Children) Enqueue(child, member, child?.Sex == Sex.Female ? "之女" : "之子", generation);
                }
                Next(p, 1);
                while (!overflow && queue.Count > 0)
                {
                    var node = queue.Dequeue();
                    if (visited++ >= start)
                    {
                        if (printed++ == pageSize) { overflow = true; break; }
                        text.Append('\n').Append(upward ? "上溯 " : "下传 ").Append(node.generation)
                            .Append(" 代　").Append(RelativeName(node.person)).Append("（").Append(node.from.Name).Append(node.relation).Append("）");
                    }
                    Next(node.person, node.generation + 1);
                }
            }
        }
    }
}
