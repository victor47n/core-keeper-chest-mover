# Changelog

## 1.0.1 - 2026-12-20 (Core Keeper 1.3.1)
- Fix: pedestals, mannequins, aquariums and display tables are no longer picked as a chest. Before, a pedestal next to a chest could be marked, took one item and the rest stayed behind.

## 1.0.0 - 2026-12-19 (Core Keeper 1.3.1)
- First release. Move everything from one chest to another without emptying it by hand. No Harmony.
- Press `J` near the chest the items leave (orange outline and arrow), then near the chest they go to. The items move right away, and the chest that received them lights up green for 0.5 s.
- No mouse needed: `J` picks the chest under the cursor (up to 1.5 tiles away) or, if there is none, the chest closest to the character (up to 6 tiles). On the second press the already marked chest is skipped. A white arrow shows which chest `J` will pick as the destination, only after the first chest is marked and only for chests the transfer can reach.
- `J` on the marked chest again, or `Backspace`, clears the marks.
- Nothing falls on the floor: what does not fit stays in the first chest, with a message. Items keep their slot when the same slot of the new chest is free (`keepSlots`, on by default).
- Solo or hosting (`hostMode`, on by default): the transfer runs in the game's own server world, so the chests can be far from each other. Tested at 86 tiles; at 110 tiles the game no longer had the chest loaded and the mod said so. If that mode fails, the client mode is tried.
- Guest in someone else's world (client mode): the same requests the chest window sends, works with or without the mod on the host. Both chests must be within about 20 tiles to the sides and 13 up or down.
- Messages use the game's font and sit above the hotbar.
- In-game options menu (Options > Interface > Chest Mover), one `cfg-<name>.json` file per setting, and a debug log with the cost per frame (`debugLogging`, off by default).
