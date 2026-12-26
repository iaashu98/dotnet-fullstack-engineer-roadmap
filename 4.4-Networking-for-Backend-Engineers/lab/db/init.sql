CREATE TABLE lab_messages (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    message text NOT NULL
);

INSERT INTO lab_messages (message) VALUES
    ('DNS found the database service.'),
    ('TCP connected to PostgreSQL on port 5432.'),
    ('The application protocol returned these rows.');
