window.weatherDashboardLocation = {
    get: () => new Promise(resolve => {
        if (!navigator.geolocation) {
            resolve({ latitude: 0, longitude: 0, error: "This browser cannot share your location. Enter coordinates or choose a station." });
            return;
        }
        navigator.geolocation.getCurrentPosition(
            position => resolve({ latitude: position.coords.latitude, longitude: position.coords.longitude, error: null }),
            error => resolve({ latitude: 0, longitude: 0, error: error.code === 1
                ? "Location permission was denied. Enter coordinates or choose a station."
                : "Your location could not be found. Enter coordinates or choose a station." }),
            { enableHighAccuracy: false, timeout: 10000, maximumAge: 300000 }
        );
    })
};
