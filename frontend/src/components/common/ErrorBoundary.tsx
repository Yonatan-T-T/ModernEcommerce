import React from 'react';
import { AlertTriangle, RefreshCw } from 'lucide-react';

interface ErrorBoundaryState {
  hasError: boolean;
}

export class ErrorBoundary extends React.Component<
  { children: React.ReactNode },
  ErrorBoundaryState
> {
  constructor(props: { children: React.ReactNode }) {
    super(props);
    this.state = { hasError: false };
  }

  static getDerivedStateFromError(): ErrorBoundaryState {
    return { hasError: true };
  }

  render() {
    if (this.state.hasError) {
      return (
        <div className="min-h-[100dvh] flex items-center justify-center p-4 bg-lumina-50 dark:bg-charcoal-900">
          <div className="max-w-md w-full bg-white dark:bg-charcoal-800 p-8 rounded-3xl border border-lumina-200 dark:border-white/10 text-center space-y-4 shadow-xl">
            <AlertTriangle className="w-10 h-10 text-amber-500 mx-auto" />
            <h1 className="font-serif text-2xl font-bold text-charcoal-900 dark:text-white">
              Something went wrong
            </h1>
            <p className="text-xs text-charcoal-500 dark:text-lumina-400">
              An unexpected error occurred while rendering this page. Please reload to continue.
            </p>
            <button
              type="button"
              onClick={() => window.location.reload()}
              className="px-6 py-2.5 rounded-full bg-charcoal-900 dark:bg-lumina-100 text-white dark:text-charcoal-900 text-xs font-semibold uppercase tracking-wider inline-flex items-center gap-2 hover:bg-roseGold transition-colors"
            >
              <RefreshCw className="w-4 h-4" />
              Reload Page
            </button>
          </div>
        </div>
      );
    }
    return this.props.children;
  }
}
