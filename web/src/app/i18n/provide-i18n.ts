import { EnvironmentProviders, isDevMode, makeEnvironmentProviders } from '@angular/core';
import { provideTransloco } from '@jsverse/transloco';
import { provideTranslocoLocale } from '@jsverse/transloco-locale';
import { provideTranslocoMessageformat } from '@jsverse/transloco-messageformat';
import { TranslocoHttpLoader } from './transloco-http-loader';

/**
 * To add a language: create public/i18n/<lang>.json, then add the language to
 * availableLangs and its locale to both mappings below.
 */
export function provideI18n(): EnvironmentProviders {
  return makeEnvironmentProviders([
    provideTransloco({
      config: {
        availableLangs: ['uk'],
        defaultLang: 'uk',
        fallbackLang: 'uk',
        // Texts use ICU syntax only, where nested plurals can contain "{{".
        interpolation: ['<<<', '>>>'],
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
      },
      loader: TranslocoHttpLoader,
    }),
    provideTranslocoMessageformat({ locales: ['uk'] }),
    provideTranslocoLocale({
      defaultLocale: 'uk-UA',
      defaultCurrency: 'UAH',
      langToLocaleMapping: { uk: 'uk-UA' },
      // The API returns hryvnias, so every locale has to map to UAH.
      localeToCurrencyMapping: { 'uk-UA': 'UAH' },
      localeConfig: {
        global: {
          currency: { minimumFractionDigits: 0, maximumFractionDigits: 0 },
          // API dates are shown exactly as received; see wallClock().
          date: { timeZone: 'UTC' },
        },
      },
    }),
  ]);
}
