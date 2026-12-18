using System.Collections.Generic;
using UnityEngine;

// Règles de BOLT, sans aucun affichage
public enum Kind { Arme, Bouclier, Laser, Kit }
public enum Attaque { Aucune, Tranchant, Perforant, Contondant }

public class Card
{
    public string image;
    public Kind kind;
    public Attaque type; // type de l'arme, ou faiblesse du bouclier
    public int cost, damage;
    public int uses; // -1 = illimité
}

public class Robot
{
    public int hp = 50;
    public List<Card> weapons = new List<Card>();
    public List<Card> shields = new List<Card>();
}

public class BoltRules
{
    public const int MaxWeapons = 5, MaxShields = 2, Durability = 3, TurnAP = 4;

    public Robot me = new Robot(), foe = new Robot();
    public List<Card> hand = new List<Card>(), deck = new List<Card>();
    public int ap = TurnAP;
    public List<Card> discard = new List<Card>();

    // tutorial = l'adversaire commence avec des cartes ; sinon, partie vierge
    public BoltRules(bool tutorial = false)
    {
        Add(4, "bim", Kind.Arme, Attaque.Contondant, 1, 1);
        Add(4, "cute", Kind.Arme, Attaque.Tranchant, 1, 1);
        Add(4, "brapioupiou", Kind.Arme, Attaque.Perforant, 1, 1);
        Add(3, "boum", Kind.Arme, Attaque.Contondant, 2, 3);
        Add(3, "handsaw", Kind.Arme, Attaque.Tranchant, 2, 3);
        Add(3, "bracanon", Kind.Arme, Attaque.Perforant, 2, 3);
        Add(2, "kaboom", Kind.Arme, Attaque.Contondant, 3, 5);
        Add(2, "propulsabre", Kind.Arme, Attaque.Tranchant, 3, 5);
        Add(2, "bratata", Kind.Arme, Attaque.Perforant, 3, 5);
        Add(4, "bouclier_contondant", Kind.Bouclier, Attaque.Contondant, 1, 0);
        Add(4, "bouclier_tranchant", Kind.Bouclier, Attaque.Tranchant, 1, 0);
        Add(4, "bouclier_perforant", Kind.Bouclier, Attaque.Perforant, 1, 0);
        Add(8, "kit", Kind.Kit, Attaque.Aucune, 1, 0);
        Add(5, "laser", Kind.Laser, Attaque.Aucune, 1, 0);

        Shuffle(deck);
        for (int i = 0; i < 5; i++) DrawFree();

        if (tutorial)
        {
            foe.weapons.Add(Take("bim"));
            foe.weapons.Add(Take("handsaw"));
            foe.shields.Add(Take("bouclier_tranchant"));
        }
    }

    void Add(int count, string image, Kind kind, Attaque type, int cost, int damage)
    {
        int uses = InitialUses(kind, cost);
        for (int i = 0; i < count; i++)
            deck.Add(new Card { image = image, kind = kind, type = type, cost = cost, damage = damage, uses = uses });
    }

    static int InitialUses(Kind kind, int cost) =>
        kind == Kind.Bouclier || (kind == Kind.Arme && cost == 3) ? Durability : -1;

    static void Shuffle(List<Card> cards)
    {
        for (int i = cards.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }

    public bool reshuffled; // vrai quand la défausse vient d'être remélangée (pour l'afficher)

    // Pioche vide : la défausse est remélangée dans la pioche, cartes usées remises à neuf
    void Refill()
    {
        if (deck.Count > 0 || discard.Count == 0) return;
        foreach (Card c in discard) c.uses = InitialUses(c.kind, c.cost);
        deck.AddRange(discard);
        discard.Clear();
        Shuffle(deck);
        reshuffled = true;
    }

    Card Take(string image)
    {
        Card c = deck.Find(x => x.image == image) ?? hand.Find(x => x.image == image);
        if (!deck.Remove(c)) { hand.Remove(c); DrawFree(); }
        return c;
    }

    public void DrawFree()
    {
        Refill();
        if (deck.Count == 0) return;
        hand.Add(deck[0]);
        deck.RemoveAt(0);
    }

    public bool Draw()
    {
        if (ap < 1) return false;
        Refill();
        if (deck.Count == 0) return false;
        ap--;
        DrawFree();
        return true;
    }

    // Vrai s'il reste au moins une action possible (piocher ou jouer une carte)
    public bool CanAct() => (ap >= 1 && (deck.Count > 0 || discard.Count > 0)) || hand.Exists(c => Refusal(c) == null);

    // Renvoie null si la carte est jouable, sinon la raison du refus
    public string Refusal(Card c)
    {
        if (c.cost > ap) return "Pas assez de PA";
        if (c.kind == Kind.Arme && me.weapons.Count >= MaxWeapons) return "5 armes maximum";
        if (c.kind == Kind.Arme && c.cost == 3 && me.weapons.Exists(w => w.cost == 3)) return "Une seule arme à 3 PA";
        if (c.kind == Kind.Bouclier && me.shields.Count >= MaxShields) return "2 boucliers maximum";
        return null;
    }

    void Pay(Card c) { ap -= c.cost; hand.Remove(c); }

    public void Equip(Card c)
    {
        Pay(c);
        (c.kind == Kind.Arme ? me.weapons : me.shields).Add(c);
    }

    public void Laser(Card laser, Card target)
    {
        Pay(laser);
        discard.Add(laser);
        foreach (var list in new[] { me.weapons, me.shields, foe.weapons, foe.shields })
            if (list.Remove(target)) discard.Add(target);
    }

    // Échange deux équipements de même catégorie sur le même robot
    public bool Swap(Card kit, Card a, Card b)
    {
        foreach (var list in new[] { me.weapons, me.shields, foe.weapons, foe.shields })
        {
            int i = list.IndexOf(a), j = list.IndexOf(b);
            if (i < 0 || j < 0 || i == j) continue;
            list[i] = b;
            list[j] = a;
            Pay(kit);
            discard.Add(kit);
            return true;
        }
        return false;
    }

    // program = les armes de l'attaquant telles qu'elles étaient au début de la phase d'attaque
    public string Attack(Robot attacker, Robot defender, Card[] program, int i)
    {
        Card w = program[i];
        int combo = 0;
        if (i == program.Length - 1 || program[i + 1].type != w.type)
            for (int j = i - 1; j >= 0 && program[j].type == w.type; j--) combo++;
        int damage = w.damage + combo;
        string result;

        Card shield = defender.shields.Count > 0 ? defender.shields[0] : null;
        if (shield != null && shield.type != w.type)
        {
            if (--shield.uses == 0) { defender.shields.Remove(shield); discard.Add(shield); }
            result = "Paré !";
        }
        else
        {
            if (shield != null) { defender.shields.Remove(shield); discard.Add(shield); }
            defender.hp = Mathf.Max(0, defender.hp - damage);
            result = (shield != null ? "Bouclier détruit ! " : "") + "-" + damage + " PV";
        }
        if (combo > 0) result += "  (combo +" + combo + ")";
        if (w.uses > 0 && --w.uses == 0) { attacker.weapons.Remove(w); discard.Add(w); }
        return result;
    }
}
