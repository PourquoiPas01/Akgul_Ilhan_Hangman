Voici toutes les commandes complètes dans l'ordre pour Ubuntu (pense juste à remplacer `ton_nom`, `ton_mdp`, `ton_utilisateur` et `<IP_LINUX>` par les tiens) :

### 1. Mise à jour, réseau et pare-feu
```bash
sudo apt update && sudo apt full-upgrade -y
ip a
sudo ufw allow "Apache Full"
sudo ufw allow OpenSSH
```

### 2. Apache
```bash
sudo apt install -y apache2
sudo systemctl enable --now apache2
sudo a2enmod rewrite deflate headers
sudo systemctl reload apache2
```

### 3. PHP et test
```bash
sudo apt install -y php php-cli libapache2-mod-php php-mysql php-curl php-gd php-intl php-xml php-zip php-mbstring
sudo systemctl reload apache2
echo "<?php phpinfo(); ?>" | sudo tee /var/www/html/test.php
```
Après avoir testé `http://<IP_LINUX>/test.php` :
```bash
sudo rm /var/www/html/test.php
```

### 4. MariaDB (base de données)
```bash
sudo apt install -y mariadb-server
sudo systemctl enable --now mariadb
sudo mysql_secure_installation
```
Créer ton utilisateur SQL administrateur :
```bash
sudo mysql -e "CREATE USER 'ton_nom'@'localhost' IDENTIFIED BY 'ton_mdp'; GRANT ALL PRIVILEGES ON *.* TO 'ton_nom'@'localhost' WITH GRANT OPTION; FLUSH PRIVILEGES;"
```

### 5. phpMyAdmin
```bash
sudo add-apt-repository universe -y
sudo apt update
sudo apt install -y phpmyadmin
```
(Sélectionne `apache2` avec Espace puis Entrée, puis `Oui`.) Si `http://<IP_LINUX>/phpmyadmin` ne répond pas :
```bash
sudo ln -s /etc/phpmyadmin/apache.conf /etc/apache2/conf-available/phpmyadmin.conf
sudo a2enconf phpmyadmin
sudo systemctl reload apache2
```

### 6. Certificat SSL et HTTPS
```bash
sudo apt install -y openssl
sudo openssl req -x509 -nodes -days 365 -newkey rsa:2048 \
  -keyout /etc/ssl/private/apache-selfsigned.key \
  -out /etc/ssl/certs/apache-selfsigned.crt
sudo sed -i 's|/etc/ssl/certs/ssl-cert-snakeoil.pem|/etc/ssl/certs/apache-selfsigned.crt|g' /etc/apache2/sites-available/default-ssl.conf
sudo sed -i 's|/etc/ssl/private/ssl-cert-snakeoil.key|/etc/ssl/private/apache-selfsigned.key|g' /etc/apache2/sites-available/default-ssl.conf
sudo a2enmod ssl
sudo a2ensite default-ssl
sudo apache2ctl configtest
sudo systemctl reload apache2
```

### 7. SSH / SFTP (et FTP optionnel)
```bash
sudo apt install -y openssh-server
sudo systemctl enable --now ssh
sudo systemctl status ssh --no-pager
```
Optionnel pour le FTP classique :
```bash
sudo apt install -y vsftpd
sudo systemctl enable --now vsftpd
```

### 8. Application web (WordPress Optionel)
```bash
sudo mysql -e "CREATE DATABASE wordpress; GRANT ALL PRIVILEGES ON wordpress.* TO 'ton_nom'@'localhost'; FLUSH PRIVILEGES;"
cd /tmp
wget https://fr.wordpress.org/latest-fr_FR.tar.gz
tar -xzf latest-fr_FR.tar.gz
sudo mv wordpress /var/www/html/wordpress
sudo chown -R www-data:www-data /var/www/html/wordpress
```
Puis termine l'installation sur `https://<IP_LINUX>/wordpress`.

### 9. Tests depuis la VM Windows
Connexion SSH en ligne de commande (CMD / PowerShell) :
```cmd
ssh ton_utilisateur@<IP_LINUX>
```
Commandes à lancer une fois connecté en SSH (CMD et PuTTY) pour les captures :
```bash
whoami
hostname
ip a
ls -la /var/www/html
systemctl status apache2 mariadb ssh --no-pager
```
Et sur FileZilla Client : hôte `sftp://<IP_LINUX>`, port `22`, avec tes identifiants Ubuntu.



sudo apt install -y unzip
cd ~/Téléchargements
unzip site-tp.zip
sudo mkdir -p /var/www/html/monsite
sudo cp -r site-tp/* /var/www/html/monsite/
sudo chown -R www-data:www-data /var/www/html/monsite
sudo mysql -e "CREATE DATABASE IF NOT EXISTS monsite CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci; GRANT ALL PRIVILEGES ON monsite.* TO 'ton_nom'@'localhost'; FLUSH PRIVILEGES;"
sudo nano /var/www/html/monsite/config.php



sudo a2enmod rewrite
sudo tee /etc/apache2/sites-available/000-default.conf > /dev/null <<'EOF'
<VirtualHost *:80>
    DocumentRoot /var/www/html

    RewriteEngine On
    RewriteCond %{HTTPS} !=on
    RewriteRule ^ https://%{HTTP_HOST}%{REQUEST_URI} [L,R=301]
</VirtualHost>
EOF
sudo apache2ctl configtest
sudo systemctl reload apache2


sudo sed -i 's|DocumentRoot /var/www/html[[:space:]]*$|DocumentRoot /var/www/html/monsite|' /etc/apache2/sites-available/default-ssl.conf
sudo apache2ctl configtest
sudo systemctl reload apache2
