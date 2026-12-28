# Dokudy web

Angular 22, Angular Material and Transloco.

Start the API first (see the README in the repository root), then:

```bash
npm install
npm start
```

The app opens at http://localhost:4200. The dev server forwards `/api` to `http://localhost:5080` (`proxy.conf.json`).

- `npm test`: unit tests
- `npm run build`: production build in `dist/`

## Translations

All interface text is in `public/i18n/uk.json`, in ICU MessageFormat (`{count, plural, …}`). To add a language, create `public/i18n/<lang>.json` and follow the comment in `src/app/i18n/provide-i18n.ts`. Country names come from the browser (`Intl.DisplayNames`). City names, stops and hotels come from the API in its own language.

## Placeholders

There are no city photos yet: `CityCover` draws a coloured tile for each city.
