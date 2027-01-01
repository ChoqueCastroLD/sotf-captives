# Changelog

## 2.1.10
- New: you can put berries and mushrooms in a feeding trough yourself, like your people already did. They have their own page in the bag: turn it with **Q** / **R**.
- Fixed: the bag also opened on weapons and armour when filling a trough or feeding a captive, who take neither. Now it only shows pages with something they can take.
- In multiplayer, every player needs this version.

## 2.1.9
- Fixed: "Offer" at the altar only saw what was in your bag. Now it also takes what lies in the colony's storehouse and in the storages inside its circle (those first, your bag last), for everything a colony needs to grow and for sacrifices.
- The Info page shows how much of what is missing is already stored, for example "20 sticks (4 + 16 stored)", and says that things only count once they are offered at the altar.
- Fixed: the notebook flickered. Each time something in the colony changed, options that should be hidden showed for a moment, right under the title.
- In multiplayer, the host or server and every player need this version.

## 2.1.8
- Fixed: whatever armour you gave a thrall, it got the simplest kind its body has: leaf on most men, which breaks at the first hit. Now leaf, bone, creepy and solafite armour look like what they are and are as strong as they should be. (Cannibals have no hide or tech armour of their own: hide becomes bone, tech becomes creepy.)
- New: better armour takes the place of the poorest pieces, so you can improve a thrall that is already fully dressed. Each armour changes two pieces.
- Armour you gave before this version becomes bone armour. Some cannibals lack a kind: women have no leaf, and muddies only wear creepy.
- Fighters in a colony take the best armour from the storehouse first.

## 2.1.7
- Fixed: captives and thralls could vanish for good while you were in a cave or a bunker. It happened to those taken from raids and search parties: the game only gives them a few hours to live, and deleted them when that time was up and every player was underground. Now they stay.
- Saves from before this version are covered too, for everyone who is still with you. Those already gone can't be brought back.

## 2.1.6
- Your captives and thralls no longer keep you from sleeping when they are close to you, and they no longer raise the chance of a visit in the night. Wild cannibals still do both.
- Your captives and thralls are no longer hurt by fences wired with electricity, nor by spiked walls.

## 2.1.5
- Fixed: with Garden Beds, an error came up ("Object reference not set to an instance of an object") the first time a farmer looked at a garden bed. It did no harm.
- Fixed: a hauler or woodcutter could stop with an error when none of the nearest logs could be reached.
- Fixed: an error when a building was torn down while a thrall was on its way to it.

## 2.1.4
- New tab in the blueprint book: the red one with the skull, at the top left. It opens the colony's six pages, starting with the altar and the tent.
- The page headers have the colour of the tab.
- Fixed: with low texture quality the colony's pages were too blurry to read.
- Fixed: once the book had been on a page added by a mod, the tabs no longer showed which page was open, and the keys for "Switch Mode" and "Close" were missing.

## 2.1.3
- Fixed: thralls walked off cliffs. Sent to something they had no way to, a blueprint over the water for example, they went there in a straight line. They now stop at an edge and look for a way around.
- Builders work on a blueprint over water or past an edge from the nearest spot they can stand on. One they can't get near is skipped, and their page says "can't get to the blueprint". They also stop going after logs at the foot of a cliff.
- Fixed: left (A) often put the notepad away instead of turning back. It turns back one page per press now, however long you hold it, and only puts the notepad away when there is nothing left to turn back to.
- Notepad: you stand still while it is open.
- Hunters and fishers hang meat and fish on your drying racks first, as long as there is a free hook. After that it goes to the storehouse.
Thanks to dhxyaa!

## 2.1.2
- Fixed: tying a captive to a stake, founding a colony and opening the notebook at the altar only reacted to a very quick tap of the key. A slower press works, too, now.
- Fixed: next to a stake, "is on your rope" could show up instead of "Tie here" while you only had captives and no thralls yet, and the key did nothing.
- Fixed: the altar only saw the captive on your rope with the rope in your hand. The rope can stay in your bag now, as at the stake.
- When there is no room for a captive in the colony, the altar says so. Holding the key still sacrifices them.
- Fixed: picking up a log, or anything else, that lies at the altar or another building also opened the notebook.
Thanks to KHERKE!

## 2.1.1
- Fixed: a new world could start with the colony of your old one: its level, everything learnt at the altar and all your thralls with their skills. It happened when you died and picked a new game on the death screen. A new world now starts empty.
- The same for loading another save from the death screen or the pause menu.
- Already have a world with a colony from an older one in it? Type `colonies` in the console (F1) to see them, then `removecolony` with its number and `yes`, for example `removecolony 1 yes`.

## 2.1.0
**Languages**
- **The whole mod now speaks Spanish, French, Brazilian Portuguese and Chinese** (Simplified and Traditional) as well as English: the notebook, what you see in front of people and buildings, the blueprint book, the radio, the questions it asks and the settings.
- It follows the language of your game, also when you change it while playing. There is nothing to set up. On a server everyone reads their own language, and old notes about your thralls are translated, too.
- Things are called what the game itself calls them in your language.
- Something reads oddly? Leave a comment, or correct it yourself: every word is in one file, `Assets/Words.txt`, on GitHub.

**Notebook**
- The list of what the storehouse holds is written in one size, and long names are no longer cut off.
- Long lines stay clear of the rings of the notebook.

Update everyone on a server, and the server itself, to this version.

## 2.0.5
**Captives**
- **A captive stays on the rope when you put the rope in your bag.** Take out your axe, fight or build: it keeps walking behind you as long as you carry a rope. You can tie it up, untie it and bind it again with the rope in the bag, too. To let one go, look at it and hold **E**. Thanks to dhxyaa!
- A thrall that is down can be helped up wherever you look at it, head and feet too. Before, only its waist counted. Thanks to dhxyaa!

**Buildings**
- **The watchtower couldn't be moved or taken down.** Look at one of its posts and press **C**, like with any other building. Thanks to dhxyaa and KHERKE!
- **It has a climbing rope now**, so you can go up and keep watch yourself. Thanks to KHERKE for the idea!
- Your own weapon takes down any building of the colony in 15 blows. It used to take hundreds. The altar of a colony still can't be broken.
- The blueprints of the colony could be invisible for the first seconds after you opened the book. Their shapes are ready beforehand now. Thanks to KHERKE!
- **Builders** no longer get stuck on a blueprint that needs something nobody has: they go on with the next one. When there is nothing they can do, they tell you what is missing ("needs ropes") instead of "no blueprints". Thanks to dhxyaa!

**Radio**
- The recipe is now a circuit board, a battery, a wire and **3 coins**. Without the coins it got in the way of every other recipe that uses those parts. Thanks to KHERKE!

Everyone on a server, and the server itself, needs this version.

## 2.0.4
- Runs only on the official RedLoader. On the Modstoke loader it now stays off and says so in the log: "This mod requires official RedLoader, you can install it using the SOTF Mods Launcher at https://sotf-mods.com/launcher".

## 2.0.3
**Founding a colony**
- **"Found it" couldn't be clicked**, so no colony could be founded with the mouse. The same went for renaming a thrall or a colony and for the box that asks before you tear down an altar. All of them take the mouse now. Thanks to fxs for the report!

**No more standing around**
- After bending down, kneeling or looking around, your people stood there until the movement had run its full length, up to ten seconds each time. Now they straighten up and go on. A good hand is really faster than a beginner, too: before, everyone took the same time.
- They bend right down for what they pick up, and with every blow at the workbench, on a building site or at a dig.
- Sometimes one stopped a few steps short of where it was going and stood there for several seconds. Fixed.
- Attacked in the middle of a gesture, a thrall defends itself at once.
- Muddies ran round and round a spot right beside them. Fixed.

**Multiplayer**
- On the other players' screens, and for everybody on a dedicated server, men stood upright in their beds all night, and hardly anyone bent down for their work. Now everybody sees the same.
- The other players see when a thrall is asleep, too.

**At the well** (with the Water Wells mod)
- They kneel down between the logs of a well or lean over its stone wall, one on each side, instead of wading into it.
- With Water Wells 2.1.5 everyone walks around a well.

**Sound**
- The whistle of another player was louder than your own. Now it is a bit quieter.

## 2.0.2: Colonies
**Captives is called Captives Colonies from now on.** It is the same mod: the new files replace the old ones, and your save goes on where it was.

**A village that looks lived in**
- Every building is furnished: rugs, stools and bowls in front of the tents and huts, buckets, benches around the pot, tools on the workbench.
- Paths get trodden between the buildings. From dusk till dawn lamps burn, and from the third level on torches light the ways.
- The storehouse fills up in front of your eyes: logs under the rack, hides and ropes on it, spears against the wall, fish and meat on the pole, and everything small on a shelf. Logs that don't fit any more are piled up beside it.
- Everyone stands where their work is: at the bench, at the pot, at the bed of the one they heal.

**Easier to handle**
- **Hold E** on a thrall for what is needed most right now: feed it, take the pile at its feet, give it the better weapon in your hand, take it along or send it back to work. The words under the key say which. **Tap E** for the notepad, as before.
- You can bind a cannibal with the rope still in your bag: hold **E**.
- On the notepad: **Take this** hands over the weapon you hold, **Give me your ...** gets it back.
- Whistle at an enemy, and your thralls run straight at it.

**Fixed**
- A captive taken into a colony while it was still on the rope ran away half a minute after its will had broken.
- After quitting to the title and loading a game again without closing the game, crates, benches, coffins and the pot were missing from the colony's buildings.
- The colony's buildings stayed standing when you quit to the title and loaded another save, started a new game or joined a server without closing the game. They never got into a save.
- A colony founded after leaving a cave or a bunker by dying or by a teleport counted as underground, and its people couldn't be seen. This is put right when you load the game.

## 2.0.1
- Fixed: the game could freeze while it was starting, or stop with an error box ("Fatal error in GC"). It struck at random. If 2.0.0 did that to you, this was why.

## 2.0.0
The big one: your thralls can have a home now. Your captives from 1.x come along with their names, weapons and armour.

**Colonies**
- Build an altar, give your colony a name and a colour, and take your thralls in. They live there, never desert and never run away. Up to four colonies on an island.
- Captives still on the rope can be taken in, too: they stay by the altar, fed by the village, until they give in.
- By yourself you hold three captives and thralls; a colony grows from 4 to 12 people in five steps, from a camp to a kingdom, with gifts and sacrifices at the altar.
- Twelve new buildings in the blueprint book, built with the game's own materials: altar, tent, large hut, feeding trough, stake, infirmary, storehouse, workshop, cooking pot, grave, temple and watchtower.
- Everything inside the borders belongs to the colony by itself. You never assign a building to anyone.
- They live by the hours of the day: they get up, pray, eat, work, sit by the fire and sleep in their own beds. Everything goes on while you are away.
- The horn: when enemies come everyone grabs what they have and defends the place.
- Twelve things to learn at the altar, from sharper tools to solafite edges.
- Faith: it wears captives down faster, and the best of them won't serve without it.

**Jobs**
- 14 jobs, and it matters who you catch: painted cannibals hunt and fight, muddies dig, gold masks heal and preach, veterans make and mend things, giants cut wood.
- New: farm, hunt, dig, craft, cook, heal, preach, mend, patrol, build, cut and carry wood.
- They learn a trade by doing it, up to master.
- The storehouse keeps what they bring, and you see it lying there. Tell the workshop what you always want to have and they keep it in stock.
- Send two of them on a journey: a master priest and a master warrior win over a new member, others bring supplies or solafite.

**Captives and thralls**
- Muddies, painted cannibals, gold masks and giants too. The stronger, the longer its will holds out.
- Wear a captive down with fear or win it over with care: it remembers.
- Five ranks: broken, servant, loyal, trusted, sworn. Each shows on the body and unlocks jobs, weapons and armour.
- Natures, feelings and friendships. You can see them in how they stand, sit and behave.
- A beaten thrall goes down instead of dying. Help it up, or another one does. In a colony the dying are carried to the infirmary.
- Your dead can be buried, but only on your colony's own ground, and their friends mourn at the grave.
- Clothes, skins, trinkets, body paint and armband colours, tried on in front of you, and names of your own.

**Giving orders**
- Tap E for the notepad, hold E to take one along or send it back to work.
- Notebook (J): everyone you hold on one page, with trade, hunger and feelings.
- Whistle (H): call everyone, let your followers wait, or point at an enemy, a blueprint or a tree.
- Radios for thralls: they hear you anywhere on the island.

**Fights and movement**
- Thralls fight with the game's own cannibal skills instead of taking turns to swing.
- Stand by with a rope in your hand and they stop hitting the one you want to bind.
- They walk with the game's own path finding, through doors, over slopes and into caves.
- Real ropes: tied wrists and a leash that hangs, tightens and slides over the ground.

**Multiplayer**
- Everything works for guests and on dedicated servers.
- The founder of a colony can name up to seven leaders who run it together.
- Nothing breaks the altar of a colony: no blow, no mutant, no explosion, no other player. Only its founder can tear it down, after confirming it.
- Server owners, and whoever hosts the game: `/colonies` and `/removecolony <name>` in the chat.

**With other mods**
- Water Wells, Garden Beds, Gone Fishing and Joyride: your people drink from the wells, water the beds, catch rare fish and fill up the vehicles.
- Modern UI 2.2 shows your colonies on the maps.
- The soldiers of Reinforcements and your thralls don't shoot at each other.

**Speed**
- Made for crowds: with 39 people in one place the mod takes about 1 ms per frame, and their AI costs the game less than before.
- Dedicated servers: every captive and thrall still did all of the game's thinking there, unseen. They don't any more: with 35 people the test server went from 31 to 44 frames per second.
- Fights among many wild cannibals: the mod no longer looks at every single thing they see and hear.
- No more short freezes the first time something happens (a meal, an order, a fight): the mod gets ready while the world loads.

**Fixed**
- Possible random crashes, and dedicated servers that crashed while starting (since 1.6.2).
- "Take this" opens the bag also when you hold something in your hand.
- A full bag no longer keeps you from giving orders to a thrall with a pile.
- Opening the backpack while leading a captive no longer counts as letting go of the rope.
- Captives and thralls no longer stand still while a player in a multiplayer game has the backpack open.
- They no longer grow angry at each other just from standing close together.
- Wild cannibals no longer drag a thrall away that was struck down.

Every player and the server need this version.

## 1.7.4
- Fixed an error (seen in crash reports) when a captive or thrall was near while the player had no camera: dead, in a cutscene or still loading.

## 1.7.3
- Fixed: on dedicated servers a broken thrall could get back up, attack players and ignore orders. The game's own cannibal brain can no longer start or carry on a fight with a captive or thrall.
- Multiplayer: orders given as a guest are sent again until the host gets them.
- Thralls following you and captives on your leash walk the way you walked, so they get through doors and round corners instead of pushing against the wall.
- New setting: thrall aggro range (0 = they never start a fight, 1 = as before, 2 = twice as far).

## 1.7.2
- Multiplayer: a player joining asks the host again (a few times) until everything has arrived, instead of missing it when the first answer gets lost.
- Multiplayer: giving, feeding, arming, tagging, tying, leading and collecting as a guest can no longer lose or duplicate the item when a network message gets lost. The request is sent again, never applied twice, and the item comes back if the host never answers.
- Multiplayer: items a thrall hands back to a guest are sent again until they arrive.
- Multiplayer: the last captive escaping or dying no longer leaves a ghost on other players' screens.
- Multiplayer: fixed the "exception thrown while handling lost packet" errors that could fill the log during heavy network traffic.
- The host and every player need this version (the network messages changed).

## 1.7.1
- Untying a captive to lead it no longer leaves a rope-sliding sound playing at the spot forever. It now plays a short rope sound once.

## 1.7.0
- Fixed: a solafite-plated weapon given to a thrall came back unplated when you swapped it for another one. The plating now stays with the weapon, through saves too.
- Works on dedicated servers: install it on the server and on every player. Before, the server could crash while loading the mod, and captives never moved or showed up for the players.
- Thralls following you and captives on your leash now go into caves and bunkers with you.
- Fixed: thralls (and tied captives) walked back to where they were caught when you went into a cave or far away. They now stay where you left them, and followers catch up with you.
- New settings: voices on/off, voice volume, how often they make idle sounds, and hunger on/off.
- Their voices match how they feel: defiant, straining or worn out on the rope; calm when a thrall is fed, restless and growling when one is going hungry.
- Much quieter: an idle sound every minute or two instead of every 20-40 seconds, never two at once from the camp, and only heard within about 35 m (fixed a voice that could be heard from anywhere).

## 1.6.3
- Smoother performance: the camp prompts no longer look around every frame when you have no rope in hand and no captives.
- More robust: an error in the captive AI or stimulus checks can no longer break the game's own cannibal thinking.
