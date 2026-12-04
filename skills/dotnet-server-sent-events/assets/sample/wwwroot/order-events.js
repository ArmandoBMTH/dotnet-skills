// Keeps one EventSource open to the order stream, starting from the position returned with the snapshot.
(() => {
  'use strict';

  const connection = document.getElementById('connection');
  const updates = document.getElementById('updates');
  const maxRetryDelay = 60000;
  let lastEventId = null;
  let retryDelay = 1000;
  let source = null;

  function show(text) {
    const item = document.createElement('li');
    // textContent, never innerHTML: event data is not trusted markup.
    item.textContent = text;
    updates.prepend(item);
    while (updates.children.length > 100) {
      updates.lastElementChild.remove();
    }
  }

  async function loadSnapshot() {
    // A real page loads its data here; the position must come from the same snapshot so no event falls in between.
    const response = await fetch('/api/orders/events/position', { credentials: 'same-origin' });
    if (!response.ok) {
      const error = new Error(`Snapshot request failed with ${response.status}.`);
      error.status = response.status;
      throw error;
    }

    const position = await response.json();
    lastEventId = position.lastEventId;
  }

  function connect() {
    const url = new URL('/api/orders/events', window.location.origin);
    if (lastEventId) {
      // EventSource cannot set headers: the first position goes in the query string. On automatic reconnections the
      // browser also sends Last-Event-ID, which the server prefers because it is newer.
      url.searchParams.set('lastEventId', lastEventId);
    }

    source = new EventSource(url);

    source.onopen = () => {
      connection.textContent = 'Connected';
      retryDelay = 1000;
    };

    source.addEventListener('ready', (event) => {
      lastEventId = event.lastEventId;
    });

    source.addEventListener('order-status-changed', (event) => {
      lastEventId = event.lastEventId;
      const change = JSON.parse(event.data);
      show(`Order ${change.orderId}: ${change.status}`);
    });

    source.addEventListener('announcement', (event) => {
      lastEventId = event.lastEventId;
      show(JSON.parse(event.data).message);
    });

    source.addEventListener('reset', async (event) => {
      // The position is too old for the server to replay: reload the state instead of showing a gap.
      source.close();
      updates.replaceChildren();
      await reconnectFromSnapshot();
    });

    source.onerror = () => {
      if (source.readyState === EventSource.CONNECTING) {
        // Network drop or normal end of the stream: the browser reconnects by itself after the retry delay.
        connection.textContent = 'Reconnecting…';
        return;
      }

      // CLOSED: the server answered with a status other than 200 (401, 429, 503...), so the browser gave up.
      source.close();
      connection.textContent = 'Disconnected; retrying…';
      const delay = retryDelay + Math.random() * 1000;
      retryDelay = Math.min(retryDelay * 2, maxRetryDelay);
      window.setTimeout(reconnectIfSignedIn, delay);
    };
  }

  async function reconnectIfSignedIn() {
    // EventSource hides the status; a light request tells a signed-out user apart from a busy server.
    try {
      const response = await fetch('/api/orders/events/position', { credentials: 'same-origin' });
      if (response.status === 401) {
        connection.textContent = 'Signed out. Sign in again to receive updates.';
        return;
      }
    } catch {
      // Network still down: try the stream anyway; its error handler backs off again.
    }

    connect();
  }

  async function reconnectFromSnapshot() {
    try {
      await loadSnapshot();
      connect();
    } catch (error) {
      if (error.status === 401) {
        connection.textContent = 'Signed out. Sign in again to receive updates.';
        return;
      }

      connection.textContent = 'Disconnected; retrying…';
      const delay = retryDelay + Math.random() * 1000;
      retryDelay = Math.min(retryDelay * 2, maxRetryDelay);
      window.setTimeout(reconnectFromSnapshot, delay);
    }
  }

  // One stream per page; close it when the page goes away so the server frees the connection at once.
  window.addEventListener('pagehide', () => source?.close());
  // A page restored from the back/forward cache resumes from its last position.
  window.addEventListener('pageshow', (event) => {
    if (event.persisted) {
      connect();
    }
  });
  reconnectFromSnapshot();
})();
