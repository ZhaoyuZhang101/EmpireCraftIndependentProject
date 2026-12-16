namespace EmpireCraft.Core
{
    // Hand-written half of Empire: a city handed to a lord as a realm of his own (fiefs, administrative divisions).
    //
    // The mod takes the city out of its realm, makes an empty realm, attaches the city and only then seats the ruler,
    // putting everything back when a step fails. Here a realm is founded in one step with its city and its ruler
    // (City.MakeOwnRealm), so everything is checked first and nothing has to be put back.
    public partial class Empire
    {
        public Realm SetEnfeoff(City capital, PersonView founder)
        {
            if (founder.Body == null)
            {
                if (capital?.Record == null || capital.IsGone() || !KingdomFounding.Available(capital)) return null;
                founder = KingdomFounding.PickFounder(capital, founder);
            }
            return founder.Body == null ? null : SetEnfeoff(capital, founder.Body);
        }

        public Realm SetEnfeoff(City capital, Person king)
        {
            Realm lord = capital?.Realm;
            if (lord == null || capital.IsGone() || king == null || !king.Alive || king.Throne != null ||
                EnfeoffmentHelper.IsRealmCapital(capital) || !king.CanFoundCivKingdom()) return null;
            capital.RemoveLeader();
            CityLeaderSummon.StepDown(king);
            Realm fief = capital.MakeOwnRealm(king);
            if (fief == null) return null;
            fief.copyMetasFromOtherKingdom(lord);
            fief.UpdateColor(lord.GetColor());
            fief.setCityMetas(capital);
            return fief;
        }
    }
}
