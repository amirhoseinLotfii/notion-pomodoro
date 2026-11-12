CREATE TABLE oauth_attempts (
    attempt_id TEXT PRIMARY KEY,
    google_sub TEXT NOT NULL,
    request_id TEXT NOT NULL,
    state_hash TEXT NOT NULL UNIQUE,
    verifier_hash TEXT NOT NULL,
    status TEXT NOT NULL CHECK (
        status IN (
            'PENDING',
            'EXCHANGING',
            'READY',
            'ACKED',
            'FAILED',
            'EXPIRED',
            'EXCHANGE_OUTCOME_UNKNOWN'
        )
    ),
    failure_code TEXT,
    attempt_expires_at INTEGER NOT NULL,
    idempotency_expires_at INTEGER NOT NULL,
    exchange_lease_id TEXT,
    exchange_lease_until INTEGER,
    handoff_expires_at INTEGER,
    encrypted_bundle TEXT,
    encryption_nonce TEXT,
    created_at INTEGER NOT NULL,
    updated_at INTEGER NOT NULL,
    UNIQUE (google_sub, request_id)
);

CREATE INDEX oauth_attempts_attempt_expiry
    ON oauth_attempts (attempt_expires_at);

CREATE INDEX oauth_attempts_handoff_expiry
    ON oauth_attempts (handoff_expires_at);

CREATE INDEX oauth_attempts_idempotency_expiry
    ON oauth_attempts (idempotency_expires_at);

CREATE TABLE refresh_operations (
    google_sub TEXT NOT NULL,
    request_id TEXT NOT NULL,
    refresh_token_hash TEXT NOT NULL,
    status TEXT NOT NULL CHECK (
        status IN (
            'PROCESSING',
            'READY',
            'ACKED',
            'FAILED',
            'EXPIRED',
            'REFRESH_OUTCOME_UNKNOWN'
        )
    ),
    failure_code TEXT,
    lease_id TEXT,
    lease_until INTEGER,
    result_expires_at INTEGER,
    idempotency_expires_at INTEGER NOT NULL,
    encrypted_result TEXT,
    encryption_nonce TEXT,
    created_at INTEGER NOT NULL,
    updated_at INTEGER NOT NULL,
    PRIMARY KEY (google_sub, request_id)
);

CREATE INDEX refresh_operations_cleanup
    ON refresh_operations (idempotency_expires_at, result_expires_at);
