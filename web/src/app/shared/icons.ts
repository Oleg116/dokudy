import { inject } from '@angular/core';
import { MatIconRegistry } from '@angular/material/icon';
import { DomSanitizer } from '@angular/platform-browser';

const heart =
  '<path d="M20.8 4.6a5.5 5.5 0 0 0-7.8 0l-1 1-1-1a5.5 5.5 0 0 0-7.8 7.8l1 1 7.8 7.4 7.8-7.4 1-1a5.5 5.5 0 0 0 0-7.8Z"/>';

const icons = {
  compass: '<circle cx="12" cy="12" r="9"/><path d="m16 8-2.5 5.5L8 16l2.5-5.5L16 8Z"/>',
  heart,
  pin: '<path d="M20 10c0 5-8 11-8 11s-8-6-8-11a8 8 0 1 1 16 0Z"/><circle cx="12" cy="10" r="2.5"/>',
  start: '<circle cx="12" cy="12" r="8"/><circle cx="12" cy="12" r="2.5"/>',
  users:
    '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2m20 0v-2a4 4 0 0 0-3-3.9M16 3.2a4 4 0 0 1 0 7.6"/><circle cx="9" cy="7" r="4"/>',
  calendar: '<rect x="3" y="5" width="18" height="16" rx="2"/><path d="M16 3v4M8 3v4M3 10h18"/>',
  moon: '<path d="M20 14.5A8.5 8.5 0 0 1 9.5 4a8.5 8.5 0 1 0 10.5 10.5Z"/>',
  wallet:
    '<path d="M20 8V6a2 2 0 0 0-2-2H6a3 3 0 0 0 0 6h15v9a1 1 0 0 1-1 1H6a3 3 0 0 1-3-3V7m18 7h-5v3h5"/><path d="M17.5 15.5h.01"/>',
  search: '<circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 4.5 4.5"/>',
  arrow: '<path d="M4 12h15m-6-6 6 6-6 6"/>',
  swap: '<path d="M8 20V4L4 8m4-4 4 4m4-4v16l-4-4m4 4 4-4"/>',
  close: '<path d="m6 6 12 12M18 6 6 18"/>',
  spark: '<path d="M12 2v4m0 12v4M2 12h4m12 0h4M5 5l3 3m8 8 3 3M19 5l-3 3m-8 8-3 3"/>',
  alert: '<path d="M12 4 2.5 20h19L12 4Zm0 6v4m0 3h.01"/>',
  train:
    '<rect x="5" y="3" width="14" height="14" rx="3"/><path d="M5 11h14M9 14h.01M15 14h.01M8 17l-2 4m10-4 2 4"/>',
  bus: '<rect x="4" y="4" width="16" height="14" rx="2"/><path d="M4 12h16M7 18v2m10-2v2M8 15h.01M16 15h.01"/>',
  walk: '<circle cx="13" cy="4" r="1.5"/><path d="m8 21 3-6 3 2v4M7 12l3-4 3 1 2 3h3M11 15l1-6"/>',
};

export type IconName = keyof typeof icons | 'heart-filled';

/** Registers the design's own icons so that <mat-icon svgIcon="…"> can use them. */
export function registerIcons(): void {
  const registry = inject(MatIconRegistry);
  const sanitizer = inject(DomSanitizer);
  const add = (name: IconName, content: string, fill: string) =>
    registry.addSvgIconLiteral(
      name,
      // Safe: the markup above is static and never contains user input.
      sanitizer.bypassSecurityTrustHtml(
        `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round">${content}</svg>`,
      ),
    );

  for (const [name, content] of Object.entries(icons)) add(name as IconName, content, 'none');
  add('heart-filled', heart, 'currentColor');
}
