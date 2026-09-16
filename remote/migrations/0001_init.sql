-- One pending request per device. created_at is Cloudflare's clock, in
-- milliseconds since the epoch, and no route can change it after insertion.
CREATE TABLE unlock_request (
    device_id   TEXT    PRIMARY KEY,
    request_id  TEXT    NOT NULL,
    fingerprint TEXT    NOT NULL,
    created_at  INTEGER NOT NULL
);

-- Append-only. Nothing in the Worker updates or deletes these rows, so this is a
-- record the laptop cannot rewrite.
CREATE TABLE request_event (
    id         INTEGER PRIMARY KEY AUTOINCREMENT,
    device_id  TEXT    NOT NULL,
    request_id TEXT    NOT NULL,
    kind       TEXT    NOT NULL CHECK (kind IN ('opened', 'replaced', 'abandoned', 'consumed')),
    at         INTEGER NOT NULL
);

CREATE INDEX ix_request_event_device ON request_event (device_id, id);
