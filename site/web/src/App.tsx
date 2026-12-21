import { useEffect, useState } from 'react';
import { DEMOS } from './demos/registry';
import { loadRBush } from './rbush/runtime';

type Status = { state: 'loading' } | { state: 'ready'; ms: number } | { state: 'failed'; error: string };

function demoFromHash() {
  const id = window.location.hash.slice(1);
  return DEMOS.find((d) => d.id === id) ?? DEMOS[0];
}

export function App() {
  const [demo, setDemo] = useState(demoFromHash);
  const [status, setStatus] = useState<Status>({ state: 'loading' });

  useEffect(() => {
    const start = performance.now();
    loadRBush().then(
      () => setStatus({ state: 'ready', ms: performance.now() - start }),
      (e: unknown) => setStatus({ state: 'failed', error: String(e) }),
    );
    const onHash = () => setDemo(demoFromHash());
    window.addEventListener('hashchange', onHash);
    return () => window.removeEventListener('hashchange', onHash);
  }, []);

  return (
    <div className="app">
      <header className="masthead">
        <div className="brand">
          <Logo />
          <div>
            <h1>RBush for .NET</h1>
            <p>A fast 2D spatial index, running live in your browser on .NET WebAssembly.</p>
          </div>
        </div>
        <div className="links">
          <RuntimeBadge status={status} />
          <a href="https://www.nuget.org/packages/XLibur.RBush">NuGet</a>
          <a href="https://github.com/XLibur/RBush">GitHub</a>
        </div>
      </header>

      <nav className="tabs" aria-label="Demos">
        {DEMOS.map((d) => (
          <a key={d.id} href={`#${d.id}`} className={d.id === demo.id ? 'active' : ''} aria-current={d.id === demo.id}>
            {d.title}
          </a>
        ))}
      </nav>

      <main>
        <section className="intro">
          <div>
            <h2>{demo.title}</h2>
            <p>{demo.summary}</p>
          </div>
          <pre className="code">
            <code>{demo.code}</code>
          </pre>
        </section>
        {status.state === 'failed' ? (
          <p className="error">The .NET runtime failed to start: {status.error}</p>
        ) : (
          <demo.Component key={demo.id} />
        )}
      </main>

      <footer>
        Every query on this page runs through the real <code>XLibur.RBush</code> assembly, hosted by a Blazor WebAssembly
        project and called from React with <code>[JSExport]</code>. Inspired by{' '}
        <a href="https://github.com/mourner/rbush">mourner/rbush</a>.
      </footer>
    </div>
  );
}

function RuntimeBadge({ status }: { status: Status }) {
  if (status.state === 'loading') return <span className="badge loading">Starting .NET…</span>;
  if (status.state === 'failed') return <span className="badge failed">.NET failed</span>;
  return <span className="badge ready">.NET ready in {Math.round(status.ms)} ms</span>;
}

function Logo() {
  return (
    <svg viewBox="0 0 48 48" width="44" height="44" aria-hidden="true">
      <rect x="3" y="3" width="42" height="42" rx="6" fill="none" stroke="#38bdf8" strokeWidth="2.5" />
      <rect x="8" y="9" width="17" height="14" rx="2" fill="none" stroke="#a78bfa" strokeWidth="2" />
      <rect x="22" y="22" width="18" height="18" rx="2" fill="none" stroke="#f472b6" strokeWidth="2" />
      <circle cx="13" cy="14" r="2" fill="#e2e8f0" />
      <circle cx="19" cy="18" r="2" fill="#e2e8f0" />
      <circle cx="28" cy="30" r="2" fill="#e2e8f0" />
      <circle cx="34" cy="27" r="2" fill="#e2e8f0" />
      <circle cx="31" cy="35" r="2" fill="#e2e8f0" />
    </svg>
  );
}
