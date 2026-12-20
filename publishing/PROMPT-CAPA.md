# Prompt da capa (Gemini)

Mesmo padrão das capas do Door Keeper, Chest Keeper, Fish Keeper e Target Keeper: painel escuro à esquerda com o título
em pedra azul-esverdeada (bordas bronze, musgo) e duas frases curtas embaixo (a de cima em azul-claro, a de baixo em
dourado), cena em pixel art à direita, ícone pequeno e brilhante no canto inferior direito.

Anexe como referência:
- `publishing/ref-titulo-chest-keeper.png` (recorte ampliado do título do Chest Keeper): **a fonte do título**;
- a capa do Chest Keeper (`core-keeper-crafting-range/publishing/cover.jpg`) e a do Door Keeper
  (`core-keeper-auto-doors/publishing/cover.jpg`): **só para as cores, as frases e o layout**;
- a primeira capa do Chest Mover (`publishing/cover.jpg`, a que está publicada): **só para a cena e o ícone do canto**
  (dois baús, contorno laranja e verde, itens no ar, ícone com baús marrons);
- 1 ou 2 prints do jogo.

O Gemini costuma recusar edição de imagem: gere de novo com referências, não peça para editar.

Depois de gerar, salve o original como `publishing/cover-source.jpeg` (ou `.jpg`); a capa de envio precisa ser
1280×720 e abaixo de 1 MB (`publishing/cover.jpg`). Peça ao Claude para reduzir.

```
Create a new wide 16:9 cover image for a video game mod. Do not edit the attached images: use them only as references.
- Attached image "title reference" (the enlarged CHEST KEEPER title): copy EXACTLY its letter shapes, layers and colors for the title. Draw every letter of CHEST MOVER as a new letter of that same lettering.
- Attached covers "Chest Keeper" and "Door Keeper": copy their colors, moss, tagline font, tagline colors and layout (dark panel on the left, scene on the right). Use them for nothing else.
- Attached cover "Chest Mover": use it only as the reference for the scene (two chests, one with an orange outline and one with a green outline, items flying between them).
- Attached game screenshots: reference for the art style, the character and the wooden chests.

Style: 2D pixel art matching the attached game screenshots, 3/4 top-down view, same pixel density, chunky sprites with a dark 1-pixel outline, muted earthy colors, warm torch light and teal glows.

Left third (dark cave panel, soft vignette, a few floating teal spores, a torch on the border between the panel and the scene): the title "CHEST MOVER" in two lines ("CHEST" above "MOVER"), lettering identical to the "CHEST KEEPER" and "DOOR KEEPER" titles of the attached covers. Letter shape: geometric, square, monoline block capitals (thin even strokes, about one fifth of the letter height, straight vertical and horizontal sides, small chamfered corners, wide gaps between letters), NOT a thick cracked-stone font. Each stroke is built in layers: a thin light-orange outline on the outside, then a thin dark-teal line, then a flat TEAL-BLUE inlaid channel (like a glass tube set in the letter) with a second thin dark-teal line inside it; the whole letter is extruded toward the bottom right with a copper-brown 3D side. Clean flat colors, no cracks, no stone texture, only 2 or 3 small patches of green moss on the top edges. Under the title, two lines of bold pixel-font text, in the same font, size and spacing as the taglines of the attached Keeper covers: "EMPTY ONE CHEST INTO ANOTHER" in light teal, and "TWO MARKS, ONE MOVE" in warm gold. Keep both lines short, nothing else written.

Right two thirds: a cozy stone-brick storage room with a dirt floor and wall torches, like the scene of the attached "Chest Mover" cover. On the left, a wooden chest with a bright orange pixel outline and a small orange arrow above it pointing up, lid open, items (ore, gems, food, tools) flying out of it in a curved arc. On the right, a second wooden chest with a bright green pixel outline and a small green arrow above it pointing down, receiving the items. A faint dotted pale-gold arc between the chests. A small adventurer with a mining helmet stands in front, looking at the flying items. A few barrels and crates at the edges, nothing else.

Bottom right corner: a small pixel-art icon of two brown wooden chests with iron bands, with two small orange circular arrows between them (the same icon as the corner of the attached "Chest Mover" cover), same size as the corner icons of the attached Keeper covers.

Crisp pixel art, clean readable composition, cozy mood, no enemies, no UI, no logos, no watermark, no other text besides the title and the two lines.
```

## Notas

- A fonte do título é o ponto difícil: o Gemini tende a inventar letras grossas de pedra rachada. Se isso voltar, anexe **só a capa do Chest Keeper** e escreva: "Redraw the word CHEST exactly as in the attached title (same letter shapes, same layers), then draw MOVER in the same lettering". Como último recurso, peça ao Claude para montar o título na mão a partir de uma capa gerada.
- Se o título sair laranja ou cinza, reforce: "title letters are teal-blue inlaid channels, exactly like the Chest Keeper title".
- Se as frases saírem compridas, peça de novo só com o título e as duas frases listados entre aspas.
- Se o Gemini puser interface (barras, botões, números), reforce: "no UI, no bars, no buttons, no numbers".
- Se o contorno dos baús sair grosso, reforce: "thin 1-pixel outline, same as the game's own item highlight".
