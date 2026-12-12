-- Runs once, when the database is first created.
-- pgvector adds a `vector` column type and distance operators; chapter 8 uses them.
CREATE EXTENSION IF NOT EXISTS vector;

-- One schema for everything the Helpdesk Copilot stores.
CREATE SCHEMA IF NOT EXISTS helpdesk;
