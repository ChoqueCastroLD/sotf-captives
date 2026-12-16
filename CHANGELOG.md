# Changelog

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
