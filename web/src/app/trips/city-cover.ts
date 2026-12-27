import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';

const COLORS = [
  '#806547',
  '#715144',
  '#775656',
  '#705940',
  '#645145',
  '#6b6047',
  '#4f6b62',
  '#4d6472',
];

/** Placeholder shown until there are city photos. */
@Component({
  selector: 'app-city-cover',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIcon],
  template: `<mat-icon svgIcon="pin" />`,
  styles: `
    :host {
      position: absolute;
      inset: 0;
      display: grid;
      place-items: center;
      color: #fff;
      --icon-size: 36px;
    }
  `,
  host: { 'aria-hidden': 'true', '[style.background-color]': 'color()' },
})
export class CityCover {
  readonly slug = input.required<string>();

  protected readonly color = computed(() => {
    const sum = [...this.slug()].reduce((total, char) => total + char.charCodeAt(0), 0);
    return COLORS[sum % COLORS.length];
  });
}
