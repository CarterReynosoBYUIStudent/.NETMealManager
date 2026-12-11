-- Run once against the PantryPal database before using database-backed recipe images.
ALTER TABLE recipe_images
    ADD COLUMN image_data LONGBLOB NULL,
    ADD COLUMN content_type VARCHAR(50) NULL;
