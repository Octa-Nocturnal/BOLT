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

// Ce qui s'est passé pendant une attaque (sert à l'affichage et aux animations)
public class AttackResult
{
    public Card weapon, shield;
    public bool parried;      // le bouclier a paré le coup
    public bool shieldBroken; // le bouclier part à la défausse (usé, ou faible face à ce type)
    public bool weaponBroken; // l'arme à durabilité est usée et part à la défausse
    public int damage, combo; // dégâts reçus par le robot (0 si paré)
    public string text;
}

public class BoltRules
{
    public const int MaxWeapons = 5, MaxShields = 2, Durability = 3, TurnAP = 4, StartingHand = 5;

    public Robot me = new Robot(), foe = new Robot();
    public List<Card> hand = new List<Card>(), deck = new List<Card>();
    public List<Card> foeHand = new List<Card>(); // main de l'adversaire (cartes faces cachées)
    public int ap = TurnAP;
    public List<Card> discard = new List<Card>();

    // tutorial = l'adversaire commence avec des cartes ; sinon, partie vierge
    public BoltRules(bool tutorial = false)
    {
        Add(4, "bim", Kind.Arme, Attaque.Contondant, 1, 1);
        Add(4, "cute", Kind.Arme, Attaque.Tranchant, 1, 1);
        Add(4, "bratata", Kind.Arme, Attaque.Perforant, 1, 1);
        Add(3, "boum", Kind.Arme, Attaque.Contondant, 2, 3);
        Add(3, "handsaw", Kind.Arme, Attaque.Tranchant, 2, 3);
        Add(3, "bracanon", Kind.Arme, Attaque.Perforant, 2, 3);
        Add(2, "kaboom", Kind.Arme, Attaque.Contondant, 3, 5);
        Add(2, "propulsabre", Kind.Arme, Attaque.Tranchant, 3, 5);
        Add(2, "brarmagedon", Kind.Arme, Attaque.Perforant, 3, 5);
        Add(4, "bouclier_contondant", Kind.Bouclier, Attaque.Contondant, 1, 0);
        Add(4, "bouclier_tranchant", Kind.Bouclier, Attaque.Tranchant, 1, 0);
        Add(4, "bouclier_perforant", Kind.Bouclier, Attaque.Perforant, 1, 0);
        Add(8, "kit", Kind.Kit, Attaque.Aucune, 1, 0);
        Add(5, "laser", Kind.Laser, Attaque.Aucune, 1, 0);

        Shuffle(deck);
        // Mise en place : 5 cartes chacun
        for (int i = 0; i < StartingHand; i++) DrawFree();
        for (int i = 0; i < StartingHand; i++) FoeDrawFree();

        if (tutorial)
        {
            Give(foe.weapons, "bim");
            Give(foe.weapons, "handsaw");
            Give(foe.shields, "bouclier_tranchant");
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

    // Prend une carte précise (pour le tutoriel) : dans la pioche, sinon dans une main (qui repioche)
    Card Take(string image)
    {
        Card c = deck.Find(x => x.image == image);
        if (c != null) { deck.Remove(c); return c; }
        c = hand.Find(x => x.image == image);
        if (c != null) { hand.Remove(c); DrawFree(); return c; }
        c = foeHand.Find(x => x.image == image);
        if (c != null) { foeHand.Remove(c); FoeDrawFree(); }
        return c;
    }

    void Give(List<Card> list, string image)
    {
        Card c = Take(image);
        if (c != null) list.Add(c);
    }

    // Pioche gratuite du joueur ; renvoie la carte piochée (null si plus rien)
    public Card DrawFree()
    {
        Refill();
        if (deck.Count == 0) return null;
        Card c = deck[0];
        deck.RemoveAt(0);
        hand.Add(c);
        return c;
    }

    // Pioche de l'adversaire (même pioche que le joueur)
    public Card FoeDrawFree()
    {
        Refill();
        if (deck.Count == 0) return null;
        Card c = deck[0];
        deck.RemoveAt(0);
        foeHand.Add(c);
        return c;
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
    public AttackResult Attack(Robot attacker, Robot defender, Card[] program, int i)
    {
        Card w = program[i];
        var r = new AttackResult { weapon = w };
        int combo = 0;
        if (i == program.Length - 1 || program[i + 1].type != w.type)
            for (int j = i - 1; j >= 0 && program[j].type == w.type; j--) combo++;
        int damage = w.damage + combo;
        r.combo = combo;

        Card shield = defender.shields.Count > 0 ? defender.shields[0] : null;
        r.shield = shield;
        if (shield != null && shield.type != w.type)
        {
            r.parried = true;
            if (--shield.uses == 0) { defender.shields.Remove(shield); discard.Add(shield); r.shieldBroken = true; }
            r.text = "Paré !";
        }
        else
        {
            if (shield != null) { defender.shields.Remove(shield); discard.Add(shield); r.shieldBroken = true; }
            defender.hp = Mathf.Max(0, defender.hp - damage);
            r.damage = damage;
            r.text = (shield != null ? "Bouclier détruit ! " : "") + "-" + damage + " PV";
        }
        if (combo > 0) r.text += "  (combo +" + combo + ")";
        if (w.uses > 0 && --w.uses == 0) { attacker.weapons.Remove(w); discard.Add(w); r.weaponBroken = true; }
        return r;
    }
}
