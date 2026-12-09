DO $$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'agent') THEN
    CREATE ROLE agent LOGIN PASSWORD 'agent';
  END IF;
END
$$;

GRANT pg_read_all_data TO agent;
ALTER ROLE agent SET default_transaction_read_only = on;
