from PIL import Image

import os

SRC = os.path.join(os.path.dirname(__file__), "..", "promo", "store-icon-300.png")
ICO_SIZES = [256, 128, 64, 48, 32, 24, 16]


def main():
    base = Image.open(SRC).convert("RGBA")
    base.resize((1024, 1024), Image.LANCZOS).save("icon_1024.png")
    base.resize((256, 256), Image.LANCZOS).save("icon_256.png")
    frames = [base.resize((n, n), Image.LANCZOS) for n in ICO_SIZES]
    frames[0].save("icon.ico", format="ICO", sizes=[(n, n) for n in ICO_SIZES], append_images=frames[1:])


if __name__ == "__main__":
    main()
