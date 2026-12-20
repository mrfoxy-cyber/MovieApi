# Demo movie posters

The built-in image generator produced one sheet of original posters. The first 18 cells were exported individually to [wwwroot/posters](../wwwroot/posters/). The two unused textures are omitted. No title or ID lookup is needed in the frontend.

The API serves these posters from its build manifest. Rebuild the API after
adding a poster. The runtime fallback is disabled so that requests to missing
API routes can return 404. Future poster uploads will need separate storage.

## Generation prompt

```text
Create ONE square production-ready raster sprite atlas texture of cinematic printed film posters for an original independent film catalog. 2560x2560. Exactly FIVE equal-width columns, FOUR equal-height rows, so there are TWENTY distinct vertical tiles. Strict orthogonal edge-to-edge rectangular grid, equally sized with no gutters, no borders, no margins or padding, no rounded corners, no overlaps, no perspective; full bleed images touch each other. Every cell is a portrait aspect ratio 4:5 film poster artwork. No outer headings, no UI. Within each poster, exquisitely composed real cinema still, tactile analog film photography, strong silhouettes and light and an art directed distinct COLOR PALETTE. Bold original editorial cinema festival key art, premium, not cartoons. Each tile has ONLY the exact movie title stated below in beautiful readable typeset lettering, integrated creatively, set large and inside the safe central area, with variety of fonts. No credits, no other writing, no ratings, no logos or simulated badges. Leave upper right corners free of text for future website controls. Each poster uses a distinctive composition, imagery should be legible at thumbnail size.
Row 1 left to right:
1 “LOST IN TIME” a small backlit person walking toward a monumental circular luminous orange portal among dark brutalist columns, atmospheric amber and black, tight modern uppercase white lettering.
2 “The Last Ferry” white car ferry on cold blue green open water and atmospheric hazy mist mountains, overhead, deep navy painterly textured sea, elegant cream italic serif.
3 “SIGNALS AT DAWN” gigantic silhouette radio telescope arrays on a ridge under a spectacular scarlet and vermilion red sunrise and huge pale sun, bold vintage condensed white block typography.
4 “THE EMPTY PLATFORM” brooding noir photograph, lonely mysterious trench coat silhouette at misty teal-lit railway station platform, luminous railway leading lines and pale yellow narrow type.
5 “Winter Letters” luminous soft pale snowy winter white and blue, young adult woman in red scarf, pensive close profile portrait facing left, dreamy analog grain, dark elegant cursive or serif type.
Row 2 left to right:
1 “THE GLASS HARBOR” rich deep blue night harbor, a dockside crane and lights reflected in the sea, large elegant title.
2 “A Quiet Promise” warm golden sunlight closeup faces of adult couple in field, sunflare, romantic soft cream serif type.
3 “THE BLUE ORCHARD” dreamy cobalt blue apple tree grove with mysterious woman framed in center wearing long ivory dress, painterly.
4 “BEFORE THE SNOW” lone tiny orange-lit cabin against a huge jagged white mountain, forest green spruce, sky gray clouds.
5 “The Paper Bridge” vintage warm coral and peach art print paper cranes flying over red bridge winding through Asian city.
Row 3 left to right:
1 “A Place to Return” deep red ornate empty theater and lone musician with guitar standing center stage.
2 “Unseen Summer” bright Mediterranean summer close up adult woman holding black retro camera by turquoise sea.
3 “ORBIT NINE” close white astronaut helmet against pure black space with enormous gold ring.
4 “ECHOES OF EUROPA” surreal cyan diver underwater with moon above.
5 “THE SILENT GUEST” mustard yellow hotel corridor a stranger at far end.
Row 4 left to right:
1 “WILD RIVERS” aerial shot of winding glacial river green mountains.
2 “BEYOND THE ICE” polar explorer trekking towering turquoise icebergs.
3 “Borderless Dreams” soft lilac desert, monumental curved concrete sculptural gate, distant wanderer.
4 abstract cinematic light leak indigo film grain texture WITHOUT TEXT.
5 abstract cinematic analogue film burnt deep orange grain texture WITHOUT TEXT.
Adhere precisely to 5 columns by 4 rows on a square canvas.
```
