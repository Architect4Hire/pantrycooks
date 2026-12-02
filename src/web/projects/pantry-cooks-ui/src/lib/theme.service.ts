import { DOCUMENT, isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';

export type PcTheme = 'light' | 'dark' | 'system';
type ResolvedTheme = Exclude<PcTheme, 'system'>;

/**
 * The page's theme: the visitor's saved choice, or the system's, applied as `data-pc-theme` on `<html>`.
 *
 * **On the server it decides nothing.** A public page is rendered once for every visitor
 * (`.claude/rules/seo-ssr.md`), so the server cannot know a preference and must not guess one: it leaves the
 * attribute off, and the stylesheet's `:root` block is the light theme. In the browser the service reads storage
 * and the system preference and sets the attribute; until then the visitor sees light, which is also what print
 * uses. Storage that throws (a private window, a blocked site) is treated as no saved choice.
 */
@Injectable({ providedIn: 'root' })
export class PcThemeService {
  private readonly document = inject(DOCUMENT);
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private readonly storageKey = 'pantry-cooks-theme';
  private readonly media =
    this.browser && typeof matchMedia === 'function' ? matchMedia('(prefers-color-scheme: dark)') : null;
  readonly preference = signal<PcTheme>('system');
  readonly resolved = signal<ResolvedTheme>('light');

  constructor() {
    if (!this.browser) return;
    const saved = this.read();
    this.set(saved === 'light' || saved === 'dark' || saved === 'system' ? saved : 'system');
    this.media?.addEventListener('change', () => this.apply(this.preference()));
  }

  set(theme: PcTheme): void {
    this.preference.set(theme);
    this.write(theme);
    this.apply(theme);
  }

  toggle(): void {
    this.set(this.resolved() === 'dark' ? 'light' : 'dark');
  }

  private apply(theme: PcTheme): void {
    const resolved: ResolvedTheme = theme === 'system' ? (this.media?.matches ? 'dark' : 'light') : theme;
    this.resolved.set(resolved);
    if (this.browser) this.document.documentElement.setAttribute('data-pc-theme', resolved);
  }

  private read(): string | null {
    try {
      return this.document.defaultView?.localStorage.getItem(this.storageKey) ?? null;
    } catch {
      return null;
    }
  }

  private write(theme: PcTheme): void {
    if (!this.browser) return;
    try {
      this.document.defaultView?.localStorage.setItem(this.storageKey, theme);
    } catch {
      // Storage refused: the choice lasts for this page only.
    }
  }
}
