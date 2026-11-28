import { Injectable, signal } from '@angular/core';

/** Runtime configuration, loaded from /config/config.json at startup (one image, many environments). */
export interface AppConfig {
  apiBaseUrl: string;
  currency: string;
  locale: string;
  features: { mockPayments: boolean };
}

const DEFAULT_CONFIG: AppConfig = {
  apiBaseUrl: '/api/v1',
  currency: 'USD',
  locale: 'en-US',
  features: { mockPayments: false },
};

@Injectable({ providedIn: 'root' })
export class AppConfigService {
  private readonly _config = signal<AppConfig>(DEFAULT_CONFIG);

  /** Current configuration. */
  readonly config = this._config.asReadonly();

  /** Called once by provideAppInitializer. Uses fetch (not HttpClient) so interceptors can depend on config. */
  async load(url = '/config/config.json'): Promise<void> {
    try {
      const response = await fetch(url, { cache: 'no-cache' });
      if (response.ok) {
        this._config.set({ ...DEFAULT_CONFIG, ...((await response.json()) as Partial<AppConfig>) });
      }
    } catch {
      // Keep defaults; the app still works against the same-origin /api/v1.
    }
  }
}
