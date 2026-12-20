# Prompt da capa (Gemini)

Mesmo padrão das capas do Door Keeper, Chest Keeper, Fish Keeper e Target Keeper: painel escuro à esquerda com o título
em pedra azul-esverdeada (bordas bronze, musgo) e duas frases curtas embaixo (a de cima em azul-claro, a de baixo em
dourado), cena em pixel art à direita, ícone pequeno e brilhante no canto inferior direito.

Anexe como referência:
- a capa do Chest Keeper (`core-keeper-crafting-range/publishing/cover.jpg`) e a do Door Keeper
  (`core-keeper-auto-doors/publishing/cover.jpg`): **só para o título, as cores e a fonte das frases**;
- a capa atual do Chest Mover (`cover-source.jpeg`): **só para a cena** (dois baús, contorno laranja e verde, itens no ar);
- 1 ou 2 prints do jogo.

O Gemini costuma recusar edição de imagem: gere de novo com referências, não peça para editar.

Depois de gerar, salve o original como `publishing/cover-source.jpeg` (ou `.jpg`); a capa de envio precisa ser
1280×720 e abaixo de 1 MB (`publishing/cover.jpg`). Peça ao Claude para reduzir.

```
Create a new wide 16:9 cover image for a video game mod. Do not edit the attached images: use them only as references.
- Attached covers "Chest Keeper" and "Door Keeper": copy EXACTLY their title lettering, colors, moss, tagline font and tagline colors, and the layout (dark panel on the left, scene on the right). Use them for nothing else.
- Attached cover "Chest Mover": use it only as the reference for the scene (two chests, one with an orange outline and one with a green outline, items flying between them).
- Attached game screenshots: reference for the art style, the character and the wooden chests.

Style: 2D pixel art matching the attached game screenshots, 3/4 top-down view, same pixel density, chunky sprites with a dark 1-pixel outline, muted earthy colors, warm torch light and teal glows.

Left third (dark cave panel, soft vignette, a few floating teal spores, a torch on the border between the panel and the scene): the title "CHEST MOVER" in two lines ("CHEST" above "MOVER"), big chunky carved-stone pixel letters with TEAL-BLUE stone faces, a darker bronze-brown 3D edge and small patches of green moss hanging from the letters, identical in style and color to the "CHEST KEEPER" and "DOOR KEEPER" titles (NOT orange). Under the title, two lines of bold pixel-font text, in the same font, size and spacing as the taglines of the attached Keeper covers: "EMPTY ONE CHEST INTO ANOTHER" in light teal, and "TWO MARKS, ONE MOVE" in warm gold. Keep both lines short, nothing else written.

Right two thirds: a cozy stone-brick storage room with a dirt floor and wall torches, like the scene of the attached "Chest Mover" cover. On the left, a wooden chest with a bright orange pixel outline and a small orange arrow above it pointing up, lid open, items (ore, gems, food, tools) flying out of it in a curved arc. On the right, a second wooden chest with a bright green pixel outline and a small green arrow above it pointing down, receiving the items. A faint dotted pale-gold arc between the chests. A small adventurer with a mining helmet stands in front, looking at the flying items. A few barrels and crates at the edges, nothing else.

Bottom right corner: a small glowing teal pixel-art icon of two chests with a circular arrow between them, same size and glow as the icons in the corner of the attached Keeper covers.

Crisp pixel art, clean readable composition, cozy mood, no enemies, no UI, no logos, no watermark, no other text besides the title and the two lines.
```

## Notas

- Se o título sair laranja de novo, reforce: "title letters are teal-blue stone, exactly like the Chest Keeper title, not orange".
- Se as frases saírem compridas, peça de novo só com o título e as duas frases listados entre aspas.
- Se o Gemini puser interface (barras, botões, números), reforce: "no UI, no bars, no buttons, no numbers".
- Se o contorno dos baús sair grosso, reforce: "thin 1-pixel outline, same as the game's own item highlight".
