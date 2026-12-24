#!/usr/bin/env python3
"""Download a pinned file for the build and test scripts. The caller checks its hash."""
import http.client
import time
import urllib.error
import urllib.request


def download(url, tries=4):
    """The bytes at url. A dropped connection or a server error is tried again after 2, 4 and 8 seconds."""
    for attempt in range(1, tries + 1):
        try:
            with urllib.request.urlopen(url, timeout=120) as response:
                return response.read()
        except (OSError, http.client.HTTPException) as error:
            refused = isinstance(error, urllib.error.HTTPError) and error.code < 500
            if refused or attempt == tries:
                raise
            print("download failed (%s), trying again" % error, flush=True)
            time.sleep(2 ** attempt)
