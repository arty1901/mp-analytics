#!/usr/bin/env python3
"""Generate Telegram initData for local Mini App development (Development only)."""

import argparse
import hashlib
import hmac
import json
import time
import urllib.parse

DEFAULT_BOT_TOKEN = "000000000:dev-bot-token-not-for-production"


def build_init_data(
    bot_token: str,
    user_id: int,
    username: str,
    first_name: str = "Dev",
    auth_date: int | None = None,
    start_param: str | None = None,
) -> str:
    fields = {
        "auth_date": str(int(auth_date if auth_date is not None else time.time())),
        "user": json.dumps(
            {"id": user_id, "first_name": first_name, "username": username},
            separators=(",", ":"),
        ),
    }
    if start_param:
        fields["start_param"] = start_param
    data_check_string = "\n".join(f"{key}={fields[key]}" for key in sorted(fields))
    secret_key = hmac.new(b"WebAppData", bot_token.encode(), hashlib.sha256).digest()
    fields["hash"] = hmac.new(secret_key, data_check_string.encode(), hashlib.sha256).hexdigest()
    return urllib.parse.urlencode(fields)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--bot-token", default=DEFAULT_BOT_TOKEN)
    parser.add_argument("--user-id", type=int, default=12345)
    parser.add_argument("--username", default="dev")
    parser.add_argument("--first-name", default="Dev")
    parser.add_argument("--start-param", default=None)
    args = parser.parse_args()
    print(
        build_init_data(
            bot_token=args.bot_token,
            user_id=args.user_id,
            username=args.username,
            first_name=args.first_name,
            start_param=args.start_param,
        )
    )


if __name__ == "__main__":
    main()
