\getenv app_key DIRECTORY_APP_KEY
CREATE ROLE directory_app LOGIN PASSWORD :'app_key';
GRANT USAGE, CREATE ON SCHEMA public TO directory_app;
