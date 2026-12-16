CREATE TABLE tickets (
    id         varchar(128)   PRIMARY KEY,
    subject    varchar(200)   NOT NULL,
    message    varchar(20000) NOT NULL,
    created_at timestamptz    NOT NULL DEFAULT now()
);

CREATE TABLE ticket_enrichments (
    ticket_id    varchar(128) PRIMARY KEY REFERENCES tickets (id) ON DELETE CASCADE,
    status       text         NOT NULL,
    category     text,
    priority     text,
    summary      text,
    attempts     integer      NOT NULL,
    last_error   text,
    completed_at timestamptz
);
