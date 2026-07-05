-- Run this in Supabase SQL Editor after creating your project.
-- Supabase already provides the "postgres" database; no CREATE DATABASE needed.

CREATE EXTENSION IF NOT EXISTS vector;

-- Optional: confirm extension is installed
SELECT extname, extversion FROM pg_extension WHERE extname = 'vector';
