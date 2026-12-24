# Captives

Knock a cannibal down, bind them with rope and drag them back to camp on a leash. Tie them to a stake, keep them fed and wait until their will breaks. A broken captive becomes a **thrall** who follows you, fights at your side, guards your base or gathers sticks and rocks for you.

![Leading a captive on a leash](screenshots/01-leash.png)

Single player and multiplayer. Every player needs the mod. Works on dedicated servers: install it on the server and on every player. Requires [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.

## How it works

1. **Subdue.** Beat a regular cannibal until they collapse, or stun or electrocute them. Men and women can be captured. Women run from a losing fight instead of collapsing: once one is badly wounded you can bind her. Mutants, creepies and some of the biggest cannibals can't be captured. A rope icon floats over a cannibal you can capture.
2. **Bind.** Hold a **Rope** in your hand, look at the subdued cannibal and press **E**. They get back up after a few seconds, wrists tied, and follow you on a rope leash. Keep the rope in your hand: switch to another item and they break free. A captive whose will is under 50 % is too scared to run: they wait 30 seconds, so take the rope and press **E** on them to lead them again.
3. **Tie up.** Stand a **stick** upright in the ground at your camp: it is not in the blueprint book, it is free-form building. Hold a stick, aim at the ground and place it when the white outline shows (the same way you stand sticks for a wall). With the rope in hand, look at the stick and press **E** to tie your captive to it. The rope stays on the stick (it uses 1 rope), and you get it back when you untie them. Look at the stick and press **E** to untie them and lead them again (the rope goes back to your hand). While tied they are never still: they pace within the rope's reach, tug at it, look around, crouch, sit or pray depending on their mood, and they turn their head to watch you when you come close.
4. **Feed.** Carry food in your inventory (meat, fish and other food) and press **E** on a hungry captive. The game's own give-item bag opens with only your food (raw meat and fish included): toss them what you want, just like handing items to Kelvin. Your weapon is put away while the bag is open. The food icon appears when they are hungry (a few hours after capture) or hurt, and you carry food. Food heals them; a meal when they were hungry also lowers their will.
5. **Intimidate.** Look at a tied captive and press **E** to intimidate them: they back away in fear and lose 8 % will. They need 45 seconds to recover before it works again (the prompt hides meanwhile). A short message shows their will each time it drops this way. Hitting a bound or tied captive also costs them 5 % will per hit (careful, they can die). Hold a severed cannibal head and show it (click): every bound or tied captive within 10 m is terrified and loses 10 % will (once every 20 seconds each).
6. **Break.** Will drops over time: fast when tied to a stake, slower on the leash, much slower when they are hungry. At 0 % they kneel, pray and become your thrall.

A starving captive gets stronger again and may **snap the rope and escape**. Escaped captives keep their GPS marker for a day. If you knock them down again you can recapture them.

![A captive's will breaks](screenshots/02-broken.png)

## Thralls

Press **E** on a thrall to raise your **tactipad** and pick an order, the same way you give orders to Kelvin (your weapon is put away and comes back when you close it):

| Order | What they do |
|---|---|
| Follow me | Walk with you and attack any cannibal or creepy nearby |
| Wait here | Wait and rest at the spot |
| Gather | Search for sticks and rocks within 25 m and bring them back. They fill a storage within 30 m first, otherwise they carry a pile. Press **E** on them to take it (works in any order, e.g. after telling them to Wait) |
| Guard here | Stand watch and attack intruders within 18 m, then return to the post |
| Set free | They leave after 10 seconds and hand back the weapon you gave them. Pick another order before that to keep them |
| Give items | Opens the give-item bag with your food, crafted axe and club, and armour |

### Weapons and armour

Hand a thrall a melee weapon and they carry it in their hand and hit much harder with it. 15 weapons work, from weakest to strongest: a stick, a severed arm or leg, a knife, bone, club, torch or golf putter, a shovel, a machete or spear, an axe (modern, tactical or fire axe) or a katana. Give them another weapon and the old one comes back to you, and so does the weapon of a thrall you set free.

The give-item bag only has slots for the crafted axe and club. For any other weapon, **hold it in your hand, look at the thrall and press E** ("Arm <name>").

![Every weapon a thrall can carry](screenshots/05-weapons.png)

Any armour you give them (leaf, bone, deer hide, tech, creepy or solafite) becomes two more pieces of armour on their body, chest and head first, up to a full suit of 10 pieces. Each cannibal wears their own style, leaf or bone, men and women alike. The armour takes hits for them and breaks piece by piece like a cannibal's.

![Armour from 0 to 10 pieces](screenshots/06-armour.png)

![A squad of thralls](screenshots/03-squad.png)

![Thralls fighting off cannibals](screenshots/04-fight.png)

### Sleep

Captives and thralls don't stop you from sleeping next to them anymore. At night, thralls told to wait or gather lie down at their spot and sleep until morning (they still wake up to fight). Tied captives also sleep at night when nobody is near.

- Thralls get hungry. Press **E** with food in your inventory to hand them food, or use **Give items** on the tactipad. Fed thralls slowly heal.
- Kelvin and Virginia leave your captives and thralls alone, and also a downed cannibal you can capture.
- Your traps know your people: captives and thralls walk over them without setting them off. A trap that someone else sets off can still hurt a thrall standing too close.
- Hit a captive and they flinch and cower. Kill them and they are gone for good.
- If you let a thrall starve, their will comes back. At 50 % they **desert** and turn wild again.
- Up to **5** captives and thralls at once. With 5, the rope icon no longer shows on downed cannibals. Each one has a name and a GPS marker.
- Everything is saved with your game.

### Caves and long trips

A thrall told to follow you, and a captive on your leash, go with you into caves and bunkers and come back out with you. Thralls you leave behind stay where you left them, however far you go or however long you are underground.

### What they sound like

Their voices tell you how they feel. A captive on the rope growls while their will is strong, strains in the middle and goes quiet as it breaks. A fed thrall just breathes; one going hungry gets restless and then growls, a warning before they walk off. They only make an idle sound every minute or two, and only nearby.

## Settings

In the game's mod settings (or `UserData/Captives.cfg`):

| Setting | Default | What it does |
|---|---|---|
| Voices | on | Their grunts, growls and whimpers. Off: they stay silent (ropes, eating and fights still sound). |
| Voice volume | 0.8 | How loud their voices are. |
| Idle sounds | 1 | How often they make sounds when nothing is happening. 0: only when something happens. 2: twice as often. |
| Hunger | on | Off: captives and thralls never get hungry, so hunger never makes a captive escape or a thrall desert. |

## Notes

- In multiplayer every player can bind, lead, tie, feed and command captives. A captive follows the player who leads or last commanded them. The 5-captive limit is shared by the whole camp.
- Captives can die. If they take too much damage while you lead them, they collapse and slowly recover.
- Console command `captives` lists your captives.

## Install

1. Install [RedLoader](https://github.com/ToniMacaroni/RedLoader) 0.8.6.
2. Get the mod from [sotf-mods.com](https://sotf-mods.com/), or build it from this repository.
3. Put `Captives.dll` and the `Captives` folder (with `manifest.json`) in the game's `Mods` folder.

## Building

Requires the .NET 6 SDK and the game with RedLoader installed, since the project references the game's assemblies.

```
dotnet build -c Release
```

The project expects the game in the default Steam folder. If yours is elsewhere, pass it with `-p:GameDir="<path to Sons Of The Forest>"` or set `GameDir` in a `Captives.csproj.user` file. Every build also copies the mod into the game's `Mods` folder; add `-p:DisableCopyToGame=True` to skip that. A Release build also writes a ready-to-install zip to `ReleaseBuild/`.

## License

MIT. See [LICENSE](LICENSE).
