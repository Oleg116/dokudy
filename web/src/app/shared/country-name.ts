import { inject, Pipe, PipeTransform } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';

const namesByLang = new Map<string, Intl.DisplayNames>();

/** Country name in the given language; an unknown code is returned as it is. */
export function countryName(code: string, lang: string): string {
  let names = namesByLang.get(lang);
  if (!names) {
    names = new Intl.DisplayNames([lang], { type: 'region' });
    namesByLang.set(lang, names);
  }
  try {
    return names.of(code) ?? code;
  } catch {
    // Malformed codes throw a RangeError.
    return code;
  }
}

/** Impure, so that the name follows the active language. */
@Pipe({ name: 'countryName', pure: false })
export class CountryNamePipe implements PipeTransform {
  private readonly transloco = inject(TranslocoService);

  transform(code: string): string {
    return countryName(code, this.transloco.activeLang());
  }
}
